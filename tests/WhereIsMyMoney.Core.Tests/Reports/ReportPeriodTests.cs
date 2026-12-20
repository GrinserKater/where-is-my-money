using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The period of a report (#86): the presets are worked out from today, the custom range is what the user chose.</summary>
public class ReportPeriodTests
{
    private static DateOnly D(int year, int month, int day) => new(year, month, day);

    [Theory]
    [InlineData(2026, 12, 20, 2026, 12, 1, 2026, 12, 31)]
    [InlineData(2026, 12, 1,  2026, 12, 1, 2026, 12, 31)]
    [InlineData(2026, 12, 31, 2026, 12, 1, 2026, 12, 31)]
    [InlineData(2026, 2,  28, 2026, 2,  1, 2026, 2,  28)]
    [InlineData(2028, 2,  10, 2028, 2,  1, 2028, 2,  29)]
    public void ThisMonth_IsTheWholeCurrentMonth(int y, int m, int d, int fy, int fm, int fd, int ty, int tm, int td)
    {
        var range = ReportPeriod.ThisMonth.Resolve(D(y, m, d));

        Assert.Equal(D(fy, fm, fd), range.From);
        Assert.Equal(D(ty, tm, td), range.To);
    }

    [Theory]
    [InlineData(2026, 12, 20, 2026, 11, 1,  2026, 11, 30)]
    [InlineData(2026, 1,  15, 2025, 12, 1,  2025, 12, 31)]   // the year before
    [InlineData(2026, 3,  31, 2026, 2,  1,  2026, 2,  28)]
    [InlineData(2028, 3,  31, 2028, 2,  1,  2028, 2,  29)]   // a leap year
    public void LastMonth_IsTheWholePreviousMonth(int y, int m, int d, int fy, int fm, int fd, int ty, int tm, int td)
    {
        var range = ReportPeriod.LastMonth.Resolve(D(y, m, d));

        Assert.Equal(D(fy, fm, fd), range.From);
        Assert.Equal(D(ty, tm, td), range.To);
    }

    [Theory]
    [InlineData(2026, 12, 20, 2026, 10, 1,  2026, 12, 31)]
    [InlineData(2026, 12, 1,  2026, 10, 1,  2026, 12, 31)]
    [InlineData(2026, 12, 31, 2026, 10, 1,  2026, 12, 31)]
    [InlineData(2026, 5,  30, 2026, 3,  1,  2026, 5,  31)]
    [InlineData(2026, 2,  15, 2025, 12, 1,  2026, 2,  28)]   // the year before
    [InlineData(2028, 2,  10, 2027, 12, 1,  2028, 2,  29)]   // a leap year
    public void Last3Months_IsTheCurrentMonthAndTheTwoBeforeIt_AllWhole(int y, int m, int d, int fy, int fm, int fd, int ty, int tm, int td)
    {
        var range = ReportPeriod.Last3Months.Resolve(D(y, m, d));

        Assert.Equal(D(fy, fm, fd), range.From);
        Assert.Equal(D(ty, tm, td), range.To);
    }

    [Theory]
    [InlineData(2026, 12, 20)]
    [InlineData(2026, 1,  1)]
    [InlineData(2028, 2,  29)]
    public void ThisYear_IsTheWholeCurrentYear(int y, int m, int d)
    {
        var range = ReportPeriod.ThisYear.Resolve(D(y, m, d));

        Assert.Equal(D(y, 1, 1), range.From);
        Assert.Equal(D(y, 12, 31), range.To);
    }

    [Fact]
    public void AllTime_HasNoLimit()
    {
        var range = ReportPeriod.AllTime.Resolve(D(2026, 12, 20));

        Assert.Null(range.From);
        Assert.Null(range.To);
    }

    [Fact]
    public void ACustomRange_IsWhatTheUserChose_WhateverTodayIs()
    {
        var range = ReportPeriod.Custom(D(2026, 3, 5), D(2026, 4, 6)).Resolve(D(2030, 1, 1));

        Assert.Equal(D(2026, 3, 5), range.From);
        Assert.Equal(D(2026, 4, 6), range.To);
    }

    [Fact]
    public void ACustomRange_MayLackEitherEnd()
    {
        var noEnd   = ReportPeriod.Custom(D(2026, 3, 5), null).Resolve(D(2026, 12, 20));
        var noStart = ReportPeriod.Custom(null, D(2026, 4, 6)).Resolve(D(2026, 12, 20));

        Assert.Equal(D(2026, 3, 5), noEnd.From);
        Assert.Null(noEnd.To);
        Assert.Null(noStart.From);
        Assert.Equal(D(2026, 4, 6), noStart.To);
    }

    [Fact]
    public void ThePresetsAndTheCustomRangeHaveTheirKinds()
    {
        Assert.Equal(ReportPeriodKind.ThisMonth,   ReportPeriod.ThisMonth.Kind);
        Assert.Equal(ReportPeriodKind.LastMonth,   ReportPeriod.LastMonth.Kind);
        Assert.Equal(ReportPeriodKind.Last3Months, ReportPeriod.Last3Months.Kind);
        Assert.Equal(ReportPeriodKind.ThisYear,    ReportPeriod.ThisYear.Kind);
        Assert.Equal(ReportPeriodKind.AllTime,     ReportPeriod.AllTime.Kind);
        Assert.Equal(ReportPeriodKind.Custom,      ReportPeriod.Custom(null, null).Kind);
    }

    [Fact]
    public void TwoPeriodsAreEqual_WhenTheyAreTheSameKindWithTheSameDates()
    {
        Assert.Equal(ReportPeriod.ThisMonth, ReportPeriod.ThisMonth);
        Assert.Equal(ReportPeriod.Custom(D(2026, 3, 5), null), ReportPeriod.Custom(D(2026, 3, 5), null));
        Assert.NotEqual(ReportPeriod.ThisMonth, ReportPeriod.LastMonth);
        Assert.NotEqual(ReportPeriod.Custom(D(2026, 3, 5), null), ReportPeriod.Custom(D(2026, 3, 6), null));
    }

    [Fact]
    public void ThePresetsAreAlwaysValid()
    {
        Assert.True(ReportPeriod.ThisMonth.IsValid);
        Assert.True(ReportPeriod.LastMonth.IsValid);
        Assert.True(ReportPeriod.Last3Months.IsValid);
        Assert.True(ReportPeriod.ThisYear.IsValid);
        Assert.True(ReportPeriod.AllTime.IsValid);
    }

    [Fact]
    public void ACustomRangeIsValid_WhenItStartsBeforeItEndsOrOnTheSameDay_OrLacksAnEnd()
    {
        Assert.True(ReportPeriod.Custom(D(2026, 3, 5), D(2026, 4, 6)).IsValid);
        Assert.True(ReportPeriod.Custom(D(2026, 3, 5), D(2026, 3, 5)).IsValid);
        Assert.True(ReportPeriod.Custom(D(2026, 3, 5), null).IsValid);
        Assert.True(ReportPeriod.Custom(null, D(2026, 3, 5)).IsValid);
        Assert.True(ReportPeriod.Custom(null, null).IsValid);
    }

    [Fact]
    public void ACustomRangeIsNotValid_WhenItStartsAfterItEnds()
    {
        Assert.False(ReportPeriod.Custom(D(2026, 4, 6), D(2026, 3, 5)).IsValid);
    }

    [Fact]
    public void TheFilterThatHasNoLimitIsAllTime()
    {
        Assert.Equal(ReportPeriod.AllTime, ReportFilter.AllTime.Period);
    }
}
