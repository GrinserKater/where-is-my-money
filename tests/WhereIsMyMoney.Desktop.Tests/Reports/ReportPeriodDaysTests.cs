using System.ComponentModel;
using System.Globalization;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>What a report says about its period (#86): with no limit it adds the days of the first and the last transaction that it counts.</summary>
public class ReportPeriodDaysTests
{
    private static ReportPeriodSelection Selection() =>
        new(new StillClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));

    private static string Day(int year, int month, int day) =>
        new DateTime(year, month, day).ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    private static readonly DaySpan Span = new(new DateOnly(2015, 1, 25), new DateOnly(2029, 12, 31));

    private static ReportViewModelBase Create(int which, FakeReportAgent agent, ReportPeriodSelection selection) => which switch
    {
        0 => new DrainByCategoryViewModel(agent, selection),
        1 => new DrainByPlaceViewModel(agent, selection),
        2 => new GainByCategoryViewModel(agent, selection),
        _ => new GainByPayerViewModel(agent, selection),
    };

    [Theory]
    [InlineData(0, TransactionType.Expense)]
    [InlineData(1, TransactionType.Expense)]
    [InlineData(2, TransactionType.Income)]
    [InlineData(3, TransactionType.Income)]
    public async Task WithNoLimit_TheDaysAreThoseOfTheTransactionsOfTheTypeThatTheReportCounts(int which, TransactionType type)
    {
        var agent     = new FakeReportAgent { Days = Span };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = Create(which, agent, selection);

        await vm.LoadAsync();

        Assert.Equal(type, Assert.Single(agent.DaysCalls));
        Assert.Equal($"All time ({Day(2015, 1, 25)} – {Day(2029, 12, 31)})", vm.PeriodText);
    }

    [Fact]
    public async Task ACustomRangeWithNeitherDateHasNoLimitEither()
    {
        var agent     = new FakeReportAgent { Days = Span };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.Custom;
        var vm = new DrainByPlaceViewModel(agent, selection);

        await vm.LoadAsync();

        Assert.Equal($"All time ({Day(2015, 1, 25)} – {Day(2029, 12, 31)})", vm.PeriodText);
    }

    [Fact]
    public async Task WhenTheFirstAndTheLastTransactionAreOnTheSameDay_ItIsShownOnce()
    {
        var agent     = new FakeReportAgent { Days = new DaySpan(new DateOnly(2026, 5, 5), new DateOnly(2026, 5, 5)) };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = new DrainByPlaceViewModel(agent, selection);

        await vm.LoadAsync();

        Assert.Equal($"All time ({Day(2026, 5, 5)})", vm.PeriodText);
    }

    [Fact]
    public async Task WithoutTransactions_ThereAreNoDaysToShow()
    {
        var agent     = new FakeReportAgent { Days = null };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = new DrainByPlaceViewModel(agent, selection);

        await vm.LoadAsync();

        Assert.Equal("All time", vm.PeriodText);
    }

    [Theory]
    [InlineData(ReportPeriodKind.ThisMonth)]
    [InlineData(ReportPeriodKind.LastMonth)]
    [InlineData(ReportPeriodKind.Last3Months)]
    [InlineData(ReportPeriodKind.ThisYear)]
    [InlineData(ReportPeriodKind.Custom)]
    public async Task APeriodWithALimit_IsDescribedByItsOwnDays_AndTheDaysOfTheTransactionsAreNotAsked(ReportPeriodKind kind)
    {
        var agent     = new FakeReportAgent { Days = Span };
        var selection = Selection();
        selection.Kind = kind;
        if (kind == ReportPeriodKind.Custom)
            selection.From = new DateTime(2026, 3, 5);
        var vm = new DrainByCategoryViewModel(agent, selection);

        await vm.LoadAsync();

        Assert.Empty(agent.DaysCalls);
        Assert.Equal(selection.Description, vm.PeriodText);
    }

    [Fact]
    public void BeforeTheFirstLoad_TheReportSaysOnlyWhatThePeriodIs()
    {
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = new DrainByCategoryViewModel(new FakeReportAgent { Days = Span }, selection);

        Assert.Equal("All time", vm.PeriodText);
    }

    [Fact]
    public async Task WhenTheDaysCannotBeRead_TheReportStillShowsItsSums_AndSaysOnlyAllTime()
    {
        var agent     = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()], FailDays = true };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = new DrainByCategoryViewModel(agent, selection);

        await vm.LoadAsync();

        Assert.Null(vm.Error);
        Assert.Single(vm.Currencies);
        Assert.Equal("All time", vm.PeriodText);
    }

    [Fact]
    public async Task WhenTheSumsCannotBeRead_TheDaysAreNotAsked()
    {
        var agent     = new FakeReportAgent { Fail = true, Days = Span };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = new DrainByCategoryViewModel(agent, selection);

        await vm.LoadAsync();

        Assert.NotNull(vm.Error);
        Assert.Empty(agent.DaysCalls);
        Assert.Equal("All time", vm.PeriodText);
    }

    [Fact]
    public async Task TheDaysAreReadAgain_WhenTheReportIsLoadedAgain()
    {
        var agent     = new FakeReportAgent { Days = Span };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = new DrainByCategoryViewModel(agent, selection);
        await vm.LoadAsync();

        agent.Days = new DaySpan(new DateOnly(2010, 2, 2), new DateOnly(2030, 3, 3));
        await vm.LoadAsync();

        Assert.Equal(2, agent.DaysCalls.Count);
        Assert.Equal($"All time ({Day(2010, 2, 2)} – {Day(2030, 3, 3)})", vm.PeriodText);
    }

    [Fact]
    public async Task WhenThePeriodGetsALimit_TheDaysGoAtOnce()
    {
        var agent     = new FakeReportAgent { Days = Span };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = new DrainByCategoryViewModel(agent, selection);
        await vm.LoadAsync();
        Assert.Contains("(", vm.PeriodText);
        agent.Manual = true;

        selection.Kind = ReportPeriodKind.ThisYear;   // the new answer has not come yet

        Assert.Equal(selection.Description, vm.PeriodText);
    }

    [Fact]
    public async Task WhenThePeriodHasNoLimitAgain_TheOldDaysAreNotShownBeforeTheNewAnswerComes()
    {
        var agent     = new FakeReportAgent { Days = Span };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm = new DrainByCategoryViewModel(agent, selection);
        await vm.LoadAsync();
        selection.Kind = ReportPeriodKind.ThisYear;
        await vm.ReloadTask;
        agent.Manual = true;

        selection.Kind = ReportPeriodKind.AllTime;

        Assert.Equal("All time", vm.PeriodText);
        agent.Pending[0].SetResult(FakeReportAgent.Answer());
        await vm.ReloadTask;
        Assert.Equal($"All time ({Day(2015, 1, 25)} – {Day(2029, 12, 31)})", vm.PeriodText);
    }

    [Fact]
    public async Task AnAnswerThatCameTooLate_ShowsNoDays()
    {
        var agent     = new FakeReportAgent { Days = Span, Manual = true };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm    = new DrainByCategoryViewModel(agent, selection);
        var first = vm.LoadAsync();                       // the sums of "All time" are on their way
        selection.Kind = ReportPeriodKind.ThisMonth;      // the period changes: a newer load starts

        agent.Pending[0].SetResult(FakeReportAgent.Answer());
        await first;
        agent.Pending[1].SetResult(FakeReportAgent.Answer());
        await vm.ReloadTask;

        Assert.Empty(agent.DaysCalls);
        Assert.Equal(selection.Description, vm.PeriodText);
    }

    [Fact]
    public async Task AnAnswerThatCameTooLate_DoesNotAskForTheDaysEvenWhenTheNewPeriodHasNoLimitEither()
    {
        var agent     = new FakeReportAgent { Days = Span, Manual = true };
        var selection = Selection();
        selection.Kind = ReportPeriodKind.AllTime;
        var vm    = new DrainByCategoryViewModel(agent, selection);
        var first = vm.LoadAsync();
        selection.Kind = ReportPeriodKind.Custom;         // a range with neither date has no limit: a newer load of the same kind starts

        agent.Pending[0].SetResult(FakeReportAgent.Answer());
        await first;
        agent.Pending[1].SetResult(FakeReportAgent.Answer());
        await vm.ReloadTask;

        Assert.Single(agent.DaysCalls);   // only for the newer load
    }

    [Fact]
    public async Task TheViewIsToldWhenTheTextChanges()
    {
        var agent     = new FakeReportAgent { Days = Span };
        var selection = Selection();
        var vm        = new DrainByCategoryViewModel(agent, selection);
        var told      = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => told.Add(e.PropertyName);

        selection.Kind = ReportPeriodKind.AllTime;
        await vm.ReloadTask;

        Assert.Contains(nameof(ReportViewModelBase.PeriodText), told);
        Assert.Equal(2, told.Count(n => n == nameof(ReportViewModelBase.PeriodText)));   // when the period changes, and when the days come
    }
}
