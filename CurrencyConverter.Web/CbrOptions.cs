namespace CurrencyConverter.Web;

/// <summary>Настройки прокси-кеша курсов (секция "Cbr" в appsettings.json).</summary>
public sealed class CbrOptions
{
    /// <summary>Адрес upstream-источника (зеркало cbr-xml-daily.ru).</summary>
    public string UpstreamUrl { get; set; } = "https://www.cbr-xml-daily.ru/daily_utf8.xml";

    /// <summary>Каталог для JSON-файлов кеша (по одному файлу на дату).</summary>
    public string CacheDirectory { get; set; } = "data";

    /// <summary>Как часто (в часах) запрашивать upstream. Курсы меняются не чаще раза в день.</summary>
    public double CacheTtlHours { get; set; } = 1;
}
