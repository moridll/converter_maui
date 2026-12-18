using CurrencyConverter.Core.Models;
using CurrencyConverter.Core.Services;
using Xunit;

namespace CurrencyConverter.Tests;

public class ConversionCalculatorTests
{
    private static readonly CurrencyInfo Usd = new("USD", "Доллар США", 1, 83.2852m);
    private static readonly CurrencyInfo Eur = new("EUR", "Евро", 1, 89.1485m);
    private static readonly CurrencyInfo Jpy = new("JPY", "Иен", 100, 51.3979m);

    [Fact]
    public void Convert_UsdToEur_UsesRubCrossRate()
    {
        var result = ConversionCalculator.Convert(100m, Usd, Eur);

        Assert.Equal(100m * 83.2852m / 89.1485m, result);
    }

    [Fact]
    public void Convert_WithNominal_GrabsUnitValue()
    {
        // 100 JPY = 51.3979 RUB => 1 JPY = 0.513979 RUB
        var result = ConversionCalculator.Convert(1000m, Jpy, Usd);

        Assert.Equal(1000m * (51.3979m / 100m) / 83.2852m, result);
    }

    [Fact]
    public void Convert_SameCurrency_ReturnsSameAmount()
    {
        Assert.Equal(50m, ConversionCalculator.Convert(50m, Usd, Usd));
    }

    [Fact]
    public void GetRate_ReturnsCrossRate()
    {
        var rate = ConversionCalculator.GetRate(Usd, Eur);

        Assert.Equal(83.2852m / 89.1485m, rate);
    }

    [Fact]
    public void Convert_ZeroRateInTarget_Throws()
    {
        var broken = new CurrencyInfo("XXX", "Сломанная", 1, 0m);

        Assert.Throws<ArgumentException>(() => ConversionCalculator.Convert(1m, Usd, broken));
    }

    [Fact]
    public void Convert_NullCurrencies_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => ConversionCalculator.Convert(1m, null!, Eur));
        Assert.Throws<ArgumentNullException>(() => ConversionCalculator.Convert(1m, Usd, null!));
    }
}
