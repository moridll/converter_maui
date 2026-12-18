using CurrencyConverter.Core.Models;

namespace CurrencyConverter.Core.Services;

/// <summary>
/// Пересчёт сумм между валютами через рубль:
/// amount * (UnitValueFrom / UnitValueTo), где UnitValue — стоимость единицы валюты в RUB.
/// </summary>
public static class ConversionCalculator
{
    /// <summary>Пересчитывает amount из валюты from в валюту to.</summary>
    public static decimal Convert(decimal amount, CurrencyInfo from, CurrencyInfo to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        var fromUnit = from.UnitValueInRub;
        var toUnit = to.UnitValueInRub;

        if (fromUnit <= 0m || toUnit <= 0m)
            throw new ArgumentException("Курсы должны быть положительными.");

        return amount * fromUnit / toUnit;
    }

    /// <summary>Курс: сколько единиц валюты to стоит 1 единица валюты from.</summary>
    public static decimal GetRate(CurrencyInfo from, CurrencyInfo to)
        => Convert(1m, from, to);
}
