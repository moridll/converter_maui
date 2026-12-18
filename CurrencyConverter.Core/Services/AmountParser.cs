using System.Globalization;

namespace CurrencyConverter.Core.Services;

/// <summary>
/// Разбор текста из поля ввода: принимает и точку, и запятую как разделитель дробной части,
/// игнорирует пробелы. Возвращает null для пустого/некорректного ввода.
/// </summary>
public static class AmountParser
{
    public static decimal? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var normalized = text.Trim().Replace(" ", string.Empty).Replace(',', '.');

        if (!decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            || value < 0m)
        {
            return null;
        }

        return value;
    }

    public static string Format(decimal value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);
}
