using CurrencyConverter.Core.Models;

namespace CurrencyConverter.Core.Services;

/// <summary>
/// Источник курсов валют. Реализация обращается к собственному web-серверу,
/// который кеширует ответы cbr-xml-daily.ru (не напрямую в интернет-зеркало).
/// </summary>
public interface ICbrService
{
    /// <summary>
    /// Возвращает курсы на запрошенную дату или ближайшую более раннюю доступную.
    /// Если курсов нет вообще — null.
    /// </summary>
    Task<RatesResult?> GetRatesForDateAsync(DateTime date, CancellationToken cancellationToken = default);
}
