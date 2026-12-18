using CurrencyConverter.Core.Services;
using Microsoft.Extensions.Logging;

namespace CurrencyConverter.Web;

/// <summary>
/// Поддерживает кеш в актуальном состоянии: upstream запрашивается не чаще,
/// чем раз в CacheTtlHours. При ошибке upstream работаем на устаревших данных.
/// </summary>
public sealed class RatesCacheRefresher(
    UpstreamClient upstream,
    JsonFileRatesStore store,
    CbrOptions options,
    ILogger<RatesCacheRefresher> logger)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task RefreshIfStaleAsync(CancellationToken cancellationToken = default)
    {
        var ttl = TimeSpan.FromHours(options.CacheTtlHours);

        if (IsFresh(store.LastUpstreamFetchUtc, ttl))
            return;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // double-check: другой поток мог уже обновить
            if (IsFresh(store.LastUpstreamFetchUtc, ttl))
                return;

            var (date, currencies) = await upstream.FetchLatestAsync(cancellationToken).ConfigureAwait(false);
            store.Save(date, currencies);
            store.MarkUpstreamFetched(DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Не удалось обновить курсы от upstream; используем кеш.");
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool IsFresh(DateTime? lastFetchUtc, TimeSpan ttl)
        => lastFetchUtc is not null && DateTime.UtcNow - lastFetchUtc.Value < ttl;
}
