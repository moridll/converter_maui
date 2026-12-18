namespace CurrencyConverter.Core.Models;

/// <summary>
/// Валюта из данных ЦБ РФ: код, наименование, номинал и курс за этот номинал в рублях.
/// </summary>
public sealed record CurrencyInfo(string Code, string Name, decimal Nominal, decimal Value)
{
    /// <summary>Стоимость одной единицы валюты в рублях (Value / Nominal).</summary>
    public decimal UnitValueInRub => Nominal > 0 ? Value / Nominal : 0m;

    /// <summary>Отображение в Picker: «USD — Доллар США».</summary>
    public override string ToString() => $"{Code} — {Name}";
}

/// <summary>
/// Результат запроса курсов на дату: может отличаться от запрошенной,
/// если ближайший доступный курс найден на более раннюю дату.
/// </summary>
public sealed record RatesResult(DateTime RequestedDate, DateTime ActualDate, IReadOnlyList<CurrencyInfo> Currencies)
{
    /// <summary>true, если курсы найдены ровно на запрошенную дату.</summary>
    public bool IsExact => RequestedDate == ActualDate;
}
