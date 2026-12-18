using CurrencyConverter.Core.Services;
using Xunit;

namespace CurrencyConverter.Tests;

public class AmountParserTests
{
    [Theory]
    [InlineData("100", 100)]
    [InlineData("100.5", 100.5)]
    [InlineData("100,5", 100.5)]
    [InlineData(" 1 000 ", 1000)]
    [InlineData("0", 0)]
    public void Parse_ValidText_ReturnsValue(string text, decimal expected)
    {
        Assert.Equal(expected, AmountParser.Parse(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("1.2.3")]
    public void Parse_InvalidText_ReturnsNull(string? text)
    {
        Assert.Null(AmountParser.Parse(text));
    }

    [Fact]
    public void Format_UsesInvariantPoint()
    {
        Assert.Equal("1234.5678", AmountParser.Format(1234.5678m));
        Assert.Equal("100", AmountParser.Format(100m));
    }
}
