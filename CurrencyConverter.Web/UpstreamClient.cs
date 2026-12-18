using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;

namespace CurrencyConverter.Web;

/// <summary>
/// Запрашивает актуальный срез курсов у upstream (cbr-xml-daily.ru).
/// </summary>
public sealed class UpstreamClient(HttpClient http)
{
    /// <summary>Возвращает дату среза и курсы. Бросает RatesNotFoundException/CbrParseException при ошибке источника.</summary>
    public async Task<(DateTime Date, List<CurrencyInfo> Currencies)> FetchLatestAsync(CancellationToken cancellationToken = default)
    {
        string xml;
        try
        {
            // Пустой относительный URI — запрос к BaseAddress (UpstreamUrl из конфигурации).
            var response = await http.GetAsync("", cancellationToken).ConfigureAwait(false);
            xml = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException ex)
        {
            throw new CbrServiceException("Не удалось получить данные от cbr-xml-daily.ru.", ex);
        }

        var (date, currencies) = CbrXmlParser.Parse(xml);
        return (date, currencies.ToList());
    }
}
