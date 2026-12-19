using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;

namespace CurrencyConverter.Web;

/// <summary>
/// Запрашивает срезы курсов у upstream (cbr-xml-daily.ru).
/// На сегодняшнюю (и более позднюю) дату — актуальный срез по UpstreamUrl,
/// на прошлую дату — архив: {base}/archive/yyyy/MM/dd/daily_utf8.xml.
/// </summary>
public sealed class UpstreamClient(HttpClient http, CbrOptions options)
{
    private readonly HttpClient _http = http;

    /// <summary>
    /// Возвращает срез курсов на запрошенную дату: (дата среза, курсы).
    /// null — если на эту дату курсов нет (404 или XML с тегом &lt;error&gt;).
    /// Бросает CbrServiceException при сетевых ошибках.
    /// </summary>
    public async Task<(DateTime Date, List<CurrencyInfo> Currencies)?> FetchForDateAsync(DateTime date, CancellationToken cancellationToken = default)
    {
        string xml;
        try
        {
            HttpResponseMessage response;
            if (date >= DateTime.Today)
            {
                // Пустой относительный URI — запрос к BaseAddress (UpstreamUrl из конфигурации).
                response = await _http.GetAsync("", cancellationToken).ConfigureAwait(false);
            }
            else
            {
                response = await _http.GetAsync(ArchiveUrlFor(date), cancellationToken).ConfigureAwait(false);
            }

            if (!response.IsSuccessStatusCode)
            {
                // На эту дату среза в источнике нет (например, выходной/праздник).
                return null;
            }

            xml = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new CbrServiceException("Не удалось получить данные от cbr-xml-daily.ru.", ex);
        }

        try
        {
            var (parsedDate, currencies) = CbrXmlParser.Parse(xml);
            return (parsedDate, currencies.ToList());
        }
        catch (RatesNotFoundException)
        {
            // Источник явно говорит, что на дату курс не задан.
            return null;
        }
    }

    /// <summary>URL архива для прошлой даты (тот же хост, что и UpstreamUrl, либо ArchiveBaseUrl).</summary>
    public Uri ArchiveUrlFor(DateTime date)
    {
        var baseUri = !string.IsNullOrWhiteSpace(options.ArchiveBaseUrl)
            ? new Uri(options.ArchiveBaseUrl, UriKind.Absolute)
            : _http.BaseAddress ?? throw new InvalidOperationException("HttpClient.BaseAddress не задан.");

        var origin = new UriBuilder(baseUri) { Path = "/" }.Uri;
        return new Uri(origin, $"/archive/{date:yyyy}/{date:MM}/{date:dd}/daily_utf8.xml");
    }
}
