using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;
using Microsoft.Extensions.Logging;

namespace CurrencyConverter.Web;

/// <summary>
/// Отдаёт курсы на запрошенную дату, используя кеш на диске и upstream (cbr-xml-daily.ru).
/// Если на дату курсов нет (выходной/праздник), откатывается по дням назад до
/// MaxFallbackDays дней — сначала в кеше, затем в архиве upstream.
/// Каждая успешно полученная дата пишется на диск (один JSON-файл на дату),
/// поэтому повторные запросы на неё не идут в upstream (пока кеш свежий по CacheTtlHours).
/// </summary>
public sealed class RatesProvider(
    UpstreamClient upstream,
    JsonFileRatesStore store,
    CbrOptions options,
    ILogger<RatesProvider> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<RatesResult?> GetRatesAsync(DateTime requested, CancellationToken cancellationToken = default)
    {
        var requestedDate = requested.Date;

        // 1) Точная дата уже в кеше (и upstream запрашивался недавно — иначе перечитаем).
        if (TryLoadFromCache(requestedDate, out var cached))
            return new RatesResult(requestedDate, requestedDate, cached);

        // 2) Сегодняшняя (или будущая) дата — актуальный срез upstream.
        if (requestedDate >= DateTime.Today)
        {
            if (IsUpstreamFresh())
            {
                // Upstream в пределах TTL уже опрашивали: не ходим повторно,
                // берём ближайшую доступную дату из кеша.
                var nearest = store.FindNearestAvailableDate(requestedDate);
                if (nearest is not null)
                    return new RatesResult(requestedDate, nearest.Value, store.Load(nearest.Value)!);
            }

            var fetched = await FetchFromUpstreamAsync(requestedDate, cancellationToken).ConfigureAwait(false);
            if (fetched is not null)
                return new RatesResult(requestedDate, fetched.Value.Date, fetched.Value.Currencies);
        }
        else
        {
            // 3) Прошлая дата — сначала архив upstream ровно на эту дату.
            var fetched = await FetchFromUpstreamAsync(requestedDate, cancellationToken).ConfigureAwait(false);
            if (fetched is not null)
                return new RatesResult(requestedDate, fetched.Value.Date, fetched.Value.Currencies);
        }

        // 4) Откат по дням назад: выходной/праздник или дата ещё не была в источнике.
        for (var offset = 1; offset <= options.MaxFallbackDays; offset++)
        {
            var earlier = requestedDate.AddDays(-offset);

            if (TryLoadFromCache(earlier, out var fromCache))
                return new RatesResult(requestedDate, earlier, fromCache);

            var earlierFetched = await FetchFromUpstreamAsync(earlier, cancellationToken).ConfigureAwait(false);
            if (earlierFetched is not null)
                return new RatesResult(requestedDate, earlierFetched.Value.Date, earlierFetched.Value.Currencies);
        }

        logger.LogWarning(
            "Курсы на {Requested:yyyy-MM-dd} не найдены (и за последние {Days} дн.).",
            requestedDate, options.MaxFallbackDays);
        return null;
    }

    /// <summary>
    /// Попадание в кеш: файл на дату существует и upstream запрашивался не ранее CacheTtlHours.
    /// </summary>
    private bool TryLoadFromCache(DateTime date, out IReadOnlyList<CurrencyInfo> currencies)
    {
        var cached = store.Load(date);
        if (cached is null || cached.Count == 0 || !IsUpstreamFresh())
        {
            currencies = [];
            return false;
        }

        currencies = cached;
        return true;
    }

    /// <summary>
    /// Запрос upstream на дату под общим замком (не долбить источник при параллельных запросах).
    /// При сетевой ошибке откатывается на то, что уже лежит на диске.
    /// </summary>
    private async Task<(DateTime Date, List<CurrencyInfo> Currencies)?> FetchFromUpstreamAsync(
        DateTime date, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // double-check: пока ждали замок, другой запрос мог уже загрузить дату.
            if (TryLoadFromCache(date, out var existing))
                return (date, existing.ToList());

            (DateTime Date, List<CurrencyInfo> Currencies)? fetched;
            try
            {
                fetched = await upstream.FetchForDateAsync(date, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Ошибка запроса upstream на {Date:yyyy-MM-dd}; используем кеш.", date);
                var stale = store.Load(date);
                return stale is { Count: > 0 } ? (date, stale.ToList()) : null;
            }

            if (fetched is null)
            {
                // Upstream на эту дату данных не дал, но на диске может быть старое —
                // отдаём его, а не откатываемся на другую дату.
                var stale = store.Load(date);
                return stale is { Count: > 0 } ? (date, stale.ToList()) : null;
            }

            store.Save(fetched.Value.Date, fetched.Value.Currencies);
            store.MarkUpstreamFetched(DateTime.UtcNow);
            logger.LogInformation(
                "Курсы на {Date:yyyy-MM-dd} загружены с upstream и записаны в кеш.", fetched.Value.Date);
            return fetched;
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool IsUpstreamFresh()
    {
        var lastFetchUtc = store.LastUpstreamFetchUtc;
        return lastFetchUtc is not null &&
               DateTime.UtcNow - lastFetchUtc.Value < TimeSpan.FromHours(options.CacheTtlHours);
    }
}
