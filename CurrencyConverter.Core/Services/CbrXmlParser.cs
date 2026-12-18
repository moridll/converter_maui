using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using CurrencyConverter.Core.Models;

namespace CurrencyConverter.Core.Services;

/// <summary>
/// Исключение, если по заданной дате курс не установлен (ответ источника — XML с тегом &lt;error&gt;).
/// </summary>
public sealed class RatesNotFoundException : Exception
{
    public RatesNotFoundException(string message) : base(message) { }
}

/// <summary>
/// Парсер XML-файла курсов ЦБ РФ (формат daily_utf8.xml зеркала cbr-xml-daily.ru).
/// Числа в источнике разделены запятой, дата — в формате dd.MM.yyyy.
/// </summary>
public static class CbrXmlParser
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static (DateTime Date, IReadOnlyList<CurrencyInfo> Currencies) Parse(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
            throw new ArgumentException("XML не может быть пустым.", nameof(xml));

        System.Xml.Linq.XDocument doc;
        try
        {
            doc = System.Xml.Linq.XDocument.Parse(xml);
        }
        catch (XmlException ex)
        {
            throw new CbrParseException("Не удалось разобрать XML курсов ЦБ РФ.", ex);
        }

        var root = doc.Root;
        if (root is null || root.Name.LocalName != "ValCurs")
        {
            // Источник отвечает структурой <error> при отсутствии курса на дату.
            var header = root?.Element("header")?.Value;
            throw new RatesNotFoundException(
                string.IsNullOrWhiteSpace(header) ? "Курс ЦБ РФ не найден." : header.Trim());
        }

        var dateAttr = root.Attribute("Date")?.Value;
        if (dateAttr is null ||
            !DateTime.TryParseExact(dateAttr, "dd.MM.yyyy", Invariant, DateTimeStyles.None, out var date))
        {
            throw new CbrParseException($"Некорректная дата курсов: '{dateAttr}'.");
        }

        var currencies = new List<CurrencyInfo>();
        foreach (var valute in root.Elements("Valute"))
        {
            var code = valute.Element("CharCode")?.Value;
            var name = valute.Element("Name")?.Value;
            var nominal = ParseDecimal(valute.Element("Nominal")?.Value, "Nominal");
            var value = ParseDecimal(valute.Element("Value")?.Value, "Value");

            if (string.IsNullOrWhiteSpace(code))
                continue;

            currencies.Add(new CurrencyInfo(
                code.Trim(),
                name?.Trim() ?? code.Trim(),
                nominal,
                value));
        }

        if (currencies.Count == 0)
            throw new CbrParseException("В XML нет ни одной валюты.");

        return (date, currencies);
    }

    private static decimal ParseDecimal(string? raw, string fieldName)
    {
        // В XML ЦБ РФ запятая всегда — разделитель дробной части («83,2852»).
        var normalized = raw?.Trim().Replace('\u00A0', ' ').Replace(',', '.') ?? string.Empty;
        if (!decimal.TryParse(normalized, NumberStyles.Number, Invariant, out var result))
        {
            throw new CbrParseException($"Некорректное значение поля {fieldName}: '{raw}'.");
        }

        return result;
    }
}

/// <summary>Ошибка структуры/содержимого XML (не путать с отсутствием курса на дату).</summary>
public sealed class CbrParseException : Exception
{
    public CbrParseException(string message) : base(message) { }
    public CbrParseException(string message, Exception inner) : base(message, inner) { }
}
