using System.Globalization;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>A clock that stands still, in the time zone of the test's choice (UTC by default).</summary>
internal sealed class StillClock(DateTimeOffset now, TimeZoneInfo? zone = null) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();

    public override TimeZoneInfo LocalTimeZone => zone ?? TimeZoneInfo.Utc;
}

/// <summary>The choice of the period of the reports (#86): the presets and the custom range, what the period is and what the report says about it.</summary>
public class ReportPeriodSelectionTests
{
    /// <summary>20 December 2026.</summary>
    private static ReportPeriodSelection Create() => new(new StillClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));

    private static string Day(int year, int month, int day) =>
        new DateTime(year, month, day).ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    private static DateTime D(int year, int month, int day) => new(year, month, day);

    [Fact]
    public void TheDefaultPeriodIsTheCurrentMonth()
    {
        var selection = Create();

        Assert.Equal(ReportPeriodKind.ThisMonth, selection.Kind);
        Assert.Equal(ReportPeriod.ThisMonth, selection.Period);
        Assert.False(selection.IsCustom);
        Assert.Null(selection.Error);
    }

    [Fact]
    public void TheDefaultPeriodIsDescribedByTheDaysOfTheCurrentMonth()
    {
        var selection = Create();

        Assert.Equal($"{Day(2026, 12, 1)} – {Day(2026, 12, 31)}", selection.Description);
        Assert.False(selection.IsAllTime);
    }

    [Fact]
    public void TodayIsTheDayOfTheLocalClock_NotOfUtc()
    {
        // 23:30 on 20 December in UTC is 01:30 on 21 December at UTC+2
        var zone      = TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2");
        var selection = new ReportPeriodSelection(new StillClock(new DateTimeOffset(2026, 12, 20, 23, 30, 0, TimeSpan.Zero), zone));

        selection.Kind = ReportPeriodKind.Last3Months;

        Assert.Equal($"{Day(2026, 9, 21)} – {Day(2026, 12, 21)}", selection.Description);
    }

    [Theory]
    [InlineData(ReportPeriodKind.LastMonth)]
    [InlineData(ReportPeriodKind.Last3Months)]
    [InlineData(ReportPeriodKind.ThisYear)]
    [InlineData(ReportPeriodKind.AllTime)]
    public void ChoosingAPreset_MakesItThePeriod_AndTellsTheReports(ReportPeriodKind kind)
    {
        var selection = Create();
        var changes   = 0;
        selection.PeriodChanged += (_, _) => changes++;

        selection.Kind = kind;

        Assert.Equal(kind, selection.Period.Kind);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void ChoosingThePresetThatIsChosenAlready_ChangesNothing()
    {
        var selection = Create();
        var changes   = 0;
        selection.PeriodChanged += (_, _) => changes++;

        selection.SelectCommand.Execute(ReportPeriodKind.ThisMonth);

        Assert.Equal(0, changes);
    }

    [Fact]
    public void TheSelectCommand_ChoosesThePreset()
    {
        var selection = Create();

        selection.SelectCommand.Execute(ReportPeriodKind.ThisYear);

        Assert.Equal(ReportPeriodKind.ThisYear, selection.Kind);
        Assert.Equal(ReportPeriod.ThisYear, selection.Period);
    }

    // ── what the report says about its period ───────────────────────────────────────────

    [Theory]
    [InlineData(ReportPeriodKind.ThisMonth,   "1 Dec 2026", "31 Dec 2026")]
    [InlineData(ReportPeriodKind.LastMonth,   "1 Nov 2026", "30 Nov 2026")]
    [InlineData(ReportPeriodKind.Last3Months, "20 Sep 2026", "20 Dec 2026")]
    [InlineData(ReportPeriodKind.ThisYear,    "1 Jan 2026", "31 Dec 2026")]
    public void ThePresetsAreDescribedByTheDaysThatTodayMakesOfThem(ReportPeriodKind kind, string from, string to)
    {
        var selection = Create();

        selection.Kind = kind;

        Assert.Equal($"{Format(from)} – {Format(to)}", selection.Description);
    }

    private static string Format(string day) => DateTime.ParseExact(day, "d MMM yyyy", CultureInfo.InvariantCulture)
        .ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    [Fact]
    public void AllTimeIsDescribedAsAllTime()
    {
        var selection = Create();

        selection.Kind = ReportPeriodKind.AllTime;

        Assert.Equal("All time", selection.Description);
        Assert.True(selection.IsAllTime);
    }

    [Fact]
    public void ACustomRangeIsDescribedByItsDays()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;
        selection.From = D(2026, 3, 5);
        selection.To   = D(2026, 4, 6);

        Assert.Equal($"{Day(2026, 3, 5)} – {Day(2026, 4, 6)}", selection.Description);
        Assert.False(selection.IsAllTime);
    }

    [Fact]
    public void ACustomRangeOfOneDayIsDescribedByThatDay()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;
        selection.From = D(2026, 3, 5);
        selection.To   = D(2026, 3, 5);

        Assert.Equal(Day(2026, 3, 5), selection.Description);
    }

    [Fact]
    public void ACustomRangeWithoutAnEndOrAStartIsDescribedAsFromOrUntil()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;

        selection.From = D(2026, 3, 5);
        Assert.Equal($"From {Day(2026, 3, 5)}", selection.Description);

        selection.From = null;
        selection.To   = D(2026, 4, 6);
        Assert.Equal($"Until {Day(2026, 4, 6)}", selection.Description);
    }

    [Fact]
    public void ACustomRangeWithNeitherEndIsAllTime()
    {
        var selection = Create();

        selection.Kind = ReportPeriodKind.Custom;

        Assert.Equal("All time", selection.Description);
        Assert.True(selection.IsAllTime);
        Assert.True(selection.IsCustom);
    }

    // ── the custom range ────────────────────────────────────────────────────────────────

    [Fact]
    public void WhileTheRangeIsCustom_EachDateThatChangesChangesThePeriod()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;
        var changes = 0;
        selection.PeriodChanged += (_, _) => changes++;

        selection.From = D(2026, 3, 5);
        selection.To   = D(2026, 4, 6);

        Assert.Equal(2, changes);
        Assert.Equal(ReportPeriod.Custom(new DateOnly(2026, 3, 5), new DateOnly(2026, 4, 6)), selection.Period);
    }

    [Fact]
    public void TheTimeOfTheDayOfADateIsLeftOut()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;

        selection.From = new DateTime(2026, 3, 5, 18, 30, 0);

        Assert.Equal(ReportPeriod.Custom(new DateOnly(2026, 3, 5), null), selection.Period);
    }

    [Fact]
    public void WhileAPresetIsChosen_TheDatesOfTheRangeChangeNothing()
    {
        var selection = Create();
        var changes   = 0;
        selection.PeriodChanged += (_, _) => changes++;

        selection.From = D(2026, 3, 5);
        selection.To   = D(2026, 4, 6);

        Assert.Equal(0, changes);
        Assert.Equal(ReportPeriod.ThisMonth, selection.Period);
    }

    [Fact]
    public void TheDatesOfTheRangeAreKept_WhenAPresetIsChosenInBetween()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;
        selection.From = D(2026, 3, 5);
        selection.To   = D(2026, 4, 6);

        selection.Kind = ReportPeriodKind.ThisYear;
        selection.Kind = ReportPeriodKind.Custom;

        Assert.Equal(ReportPeriod.Custom(new DateOnly(2026, 3, 5), new DateOnly(2026, 4, 6)), selection.Period);
    }

    [Fact]
    public void ARangeThatStartsAfterItEnds_IsReported_AndIsNotApplied()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;
        selection.From = D(2026, 3, 5);
        selection.To   = D(2026, 4, 6);
        var applied = selection.Period;
        var changes = 0;
        selection.PeriodChanged += (_, _) => changes++;

        selection.From = D(2026, 5, 1);

        Assert.Equal("The start date is after the end date.", selection.Error);
        Assert.Equal(applied, selection.Period);
        Assert.Equal(0, changes);
        Assert.Equal($"{Day(2026, 3, 5)} – {Day(2026, 4, 6)}", selection.Description);   // what is counted still
    }

    [Fact]
    public void WhenTheRangeIsMended_TheErrorGoesAway_AndThePeriodIsApplied()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;
        selection.From = D(2026, 3, 5);
        selection.To   = D(2026, 4, 6);
        selection.From = D(2026, 5, 1);
        var changes = 0;
        selection.PeriodChanged += (_, _) => changes++;

        selection.To = D(2026, 6, 1);

        Assert.Null(selection.Error);
        Assert.Equal(1, changes);
        Assert.Equal(ReportPeriod.Custom(new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 1)), selection.Period);
    }

    [Fact]
    public void ChoosingAPreset_TakesTheErrorOfTheRangeAway()
    {
        var selection = Create();
        selection.Kind = ReportPeriodKind.Custom;
        selection.From = D(2026, 5, 1);
        selection.To   = D(2026, 4, 6);
        Assert.NotNull(selection.Error);

        selection.Kind = ReportPeriodKind.LastMonth;

        Assert.Null(selection.Error);
        Assert.Equal(ReportPeriod.LastMonth, selection.Period);
    }

    [Fact]
    public void ARangeThatIsNotValid_IsReportedAtOnce_WhenCustomIsChosen()
    {
        var selection = Create();
        selection.From = D(2026, 5, 1);
        selection.To   = D(2026, 4, 6);
        Assert.Null(selection.Error);   // a preset is chosen: the dates do not matter

        selection.Kind = ReportPeriodKind.Custom;

        Assert.Equal("The start date is after the end date.", selection.Error);
        Assert.Equal(ReportPeriod.ThisMonth, selection.Period);   // the last period that could be applied
    }

    // ── what the view is told ───────────────────────────────────────────────────────────

    [Fact]
    public void TheViewIsToldWhenTheDescriptionTheErrorAndTheKindChange()
    {
        var selection = Create();
        var told      = new List<string?>();
        selection.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        selection.Kind = ReportPeriodKind.Custom;
        selection.From = D(2026, 5, 1);
        selection.To   = D(2026, 4, 6);

        Assert.Contains(nameof(ReportPeriodSelection.Kind), told);
        Assert.Contains(nameof(ReportPeriodSelection.IsCustom), told);
        Assert.Contains(nameof(ReportPeriodSelection.Description), told);
        Assert.Contains(nameof(ReportPeriodSelection.IsAllTime), told);
        Assert.Contains(nameof(ReportPeriodSelection.Error), told);
        Assert.Contains(nameof(ReportPeriodSelection.Period), told);
    }
}
