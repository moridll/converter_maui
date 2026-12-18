using CurrencyConverter.Core.Services;
using Xunit;

namespace CurrencyConverter.Tests;

public class CbrXmlParserTests
{
    private const string SampleXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <ValCurs Date="18.12.2026" name="Foreign Currency Market">
          <Valute ID="R01235">
            <NumCode>840</NumCode>
            <CharCode>USD</CharCode>
            <Nominal>1</Nominal>
            <Name>Доллар США</Name>
            <Value>83,2852</Value>
            <VunitRate>83,2852</VunitRate>
          </Valute>
          <Valute ID="R01239">
            <NumCode>978</NumCode>
            <CharCode>EUR</CharCode>
            <Nominal>1</Nominal>
            <Name>Евро</Name>
            <Value>89,1485</Value>
            <VunitRate>89,1485</VunitRate>
          </Valute>
          <Valute ID="R01820">
            <NumCode>392</NumCode>
            <CharCode>JPY</CharCode>
            <Nominal>100</Nominal>
            <Name>Иен</Name>
            <Value>51,3979</Value>
            <VunitRate>0,513979</VunitRate>
          </Valute>
        </ValCurs>
        """;

    private const string ErrorXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <error>
          <header>Ошибка: курс ЦБ РФ на эту дату не задан или указана ошибочная дата</header>
        </error>
        """;

    [Fact]
    public void Parse_ValidXml_ReturnsDateAndCurrencies()
    {
        var (date, currencies) = CbrXmlParser.Parse(SampleXml);

        Assert.Equal(new DateTime(2026, 12, 18), date);
        Assert.Equal(3, currencies.Count);
    }

    [Fact]
    public void Parse_CommaDecimals_AreParsed()
    {
        var (_, currencies) = CbrXmlParser.Parse(SampleXml);

        var usd = currencies.Single(c => c.Code == "USD");
        Assert.Equal("Доллар США", usd.Name);
        Assert.Equal(1m, usd.Nominal);
        Assert.Equal(83.2852m, usd.Value);
    }

    [Fact]
    public void Parse_NominalCurrency_UnitValueIsPerSingleUnit()
    {
        var (_, currencies) = CbrXmlParser.Parse(SampleXml);

        var jpy = currencies.Single(c => c.Code == "JPY");
        Assert.Equal(100m, jpy.Nominal);
        Assert.Equal(51.3979m, jpy.Value);
        Assert.Equal(0.513979m, jpy.UnitValueInRub);
    }

    [Fact]
    public void Parse_ErrorXml_ThrowsRatesNotFound()
    {
        var ex = Assert.Throws<RatesNotFoundException>(() => CbrXmlParser.Parse(ErrorXml));

        Assert.Contains("не задан", ex.Message);
    }

    [Fact]
    public void Parse_EmptyXml_Throws()
    {
        Assert.Throws<ArgumentException>(() => CbrXmlParser.Parse("   "));
    }

    [Fact]
    public void Parse_UnknownRoot_ThrowsRatesNotFound()
    {
        Assert.Throws<RatesNotFoundException>(() => CbrXmlParser.Parse("<not-xml/>"));
    }

    [Fact]
    public void Parse_GarbageText_ThrowsParseError()
    {
        Assert.Throws<CbrParseException>(() => CbrXmlParser.Parse("hello world"));
    }

    [Fact]
    public void Parse_BadDate_ThrowsParseError()
    {
        const string bad = """
            <ValCurs Date="garbage" name="x">
              <Valute><CharCode>USD</CharCode><Nominal>1</Nominal><Name>Доллар</Name><Value>83,2852</Value></Valute>
            </ValCurs>
            """;

        Assert.Throws<CbrParseException>(() => CbrXmlParser.Parse(bad));
    }
}
