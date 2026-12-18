using CurrencyConverter.Core.Services;
using Xunit;

namespace CurrencyConverter.Tests;

public class DateFallbackTests
{
    private static readonly DateTime Friday = new(2026, 12, 18);
    private static readonly DateTime Saturday = new(2026, 12, 19);
    private static readonly DateTime Sunday = new(2026, 12, 20);
    private static readonly DateTime Monday = new(2026, 12, 21);

    [Fact]
    public void FindNearest_ExactDateAvailable_ReturnsIt()
    {
        var result = DateFallback.FindNearestAvailableDate(Friday, [Friday]);

        Assert.Equal(Friday, result);
    }

    [Fact]
    public void FindNearest_WeekendRequested_FallsBackToFriday()
    {
        List<DateTime> available = [new DateTime(2026, 12, 14), Friday];

        var result = DateFallback.FindNearestAvailableDate(Saturday, available);

        Assert.Equal(Friday, result);
    }

    [Fact]
    public void FindNearest_PicksLatestNotAfterRequested()
    {
        List<DateTime> available = [new DateTime(2026, 12, 14), new DateTime(2026, 12, 16), new DateTime(2026, 12, 25)];

        var result = DateFallback.FindNearestAvailableDate(new DateTime(2026, 12, 17), available);

        Assert.Equal(new DateTime(2026, 12, 16), result);
    }

    [Fact]
    public void FindNearest_FutureRequested_ReturnsLatestAvailable()
    {
        List<DateTime> available = [new DateTime(2026, 12, 14), Friday];

        var result = DateFallback.FindNearestAvailableDate(new DateTime(2027, 1, 1), available);

        Assert.Equal(Friday, result);
    }

    [Fact]
    public void FindNearest_NothingAtOrBeforeRequested_ReturnsNull()
    {
        List<DateTime> available = [Monday, new DateTime(2026, 12, 22)];

        var result = DateFallback.FindNearestAvailableDate(Friday, available);

        Assert.Null(result);
    }

    [Fact]
    public void FindNearest_EmptyAvailable_ReturnsNull()
    {
        Assert.Null(DateFallback.FindNearestAvailableDate(Friday, []));
    }
}
