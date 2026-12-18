namespace CurrencyConverter.Core.Services;

/// <summary>
/// Логика «отката по дням назад»: из набора доступных дат выбирается самая поздняя,
/// не позже запрошенной. Используется web-сервером и покрывается unit-тестами.
/// </summary>
public static class DateFallback
{
    /// <summary>
    /// Возвращает самую позднюю доступную дату &lt;= requested, либо null, если такой нет.
    /// </summary>
    public static DateTime? FindNearestAvailableDate(DateTime requested, IEnumerable<DateTime> available)
    {
        DateTime? best = null;

        foreach (var date in available)
        {
            if (date > requested)
                continue;

            if (best is null || date > best.Value)
                best = date;
        }

        return best;
    }
}
