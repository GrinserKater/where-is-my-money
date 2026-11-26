using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>Composing the moment of a transaction from a date and a time of day (shared by the dialog and the import).</summary>
public class TransactionTimeTests
{
    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    [Theory]
    [InlineData(2026, 1, 15, 1)]
    [InlineData(2026, 7, 15, 2)]
    public void Compose_UsesOffsetValidOnThatDate(int year, int month, int day, int expectedOffsetHours)
    {
        var result = TransactionTime.Compose(new DateTime(year, month, day), 10, 30, Zurich);

        Assert.Equal(TimeSpan.FromHours(expectedOffsetHours), result.Offset);
        Assert.Equal(new DateTime(year, month, day, 10, 30, 0), result.DateTime);
    }

    [Fact]
    public void Compose_IgnoresTimeOfDayOfTheDate()
    {
        var result = TransactionTime.Compose(new DateTime(2026, 7, 15, 23, 59, 59), 8, 5, Zurich);

        Assert.Equal(new DateTime(2026, 7, 15, 8, 5, 0), result.DateTime);
    }

    [Fact]
    public void Compose_KeepsTheWallClock_InAnyZone()
    {
        var tokyo  = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");
        var result = TransactionTime.Compose(new DateTime(2026, 3, 14), 23, 45, tokyo);

        Assert.Equal(new DateTime(2026, 3, 14, 23, 45, 0), result.DateTime);
        Assert.Equal(TimeSpan.FromHours(9), result.Offset);
    }
}
