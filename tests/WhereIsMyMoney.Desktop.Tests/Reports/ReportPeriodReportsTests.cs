using System.ComponentModel;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The reports and the period (#86): what they ask the agent for, when they load again, and how the period stays when another report is opened.</summary>
public class ReportPeriodReportsTests
{
    private static ReportPeriodSelection Selection() =>
        new(new StillClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));

    private static IEnumerable<object[]> Reports() =>
    [
        [(Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase>)((a, p) => new DrainByCategoryViewModel(a, p))],
        [(Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase>)((a, p) => new DrainByPlaceViewModel(a, p))],
        [(Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase>)((a, p) => new GainByCategoryViewModel(a, p))],
        [(Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase>)((a, p) => new GainByPayerViewModel(a, p))],
    ];

    public static TheoryData<Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase>> AllReports()
    {
        var data = new TheoryData<Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase>>();
        foreach (var report in Reports())
            data.Add((Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase>)report[0]);
        return data;
    }

    // ── what a report asks for ──────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task EveryReportAsksTheAgentForThePeriodOfTheSelection(Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase> create)
    {
        var agent     = new FakeReportAgent();
        var selection = Selection();
        selection.Kind = ReportPeriodKind.LastMonth;
        var vm = create(agent, selection);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(ReportPeriod.LastMonth, filter.Period);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task AReportWithoutASelectionOfItsOwn_CountsTheCurrentMonth(Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase> create)
    {
        var agent = new FakeReportAgent();
        var vm    = create(agent, new ReportPeriodSelection());

        await vm.LoadAsync();

        Assert.Equal(ReportPeriod.ThisMonth, Assert.Single(agent.Filters).Period);
    }

    [Fact]
    public async Task AReportBuiltWithoutASelection_HasOneThatCountsTheCurrentMonth()
    {
        var agent = new FakeReportAgent();
        var vm    = new DrainByCategoryViewModel(agent);

        await vm.LoadAsync();

        Assert.Equal(ReportPeriod.ThisMonth, Assert.Single(agent.Filters).Period);
        Assert.Equal(ReportPeriodKind.ThisMonth, vm.Period.Kind);
    }

    // ── a change of the period ──────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task WhenThePeriodChanges_TheReportLoadsAgainForTheNewPeriod(Func<IReportAgent, ReportPeriodSelection, ReportViewModelBase> create)
    {
        var agent     = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var selection = Selection();
        var vm        = create(agent, selection);
        await vm.LoadAsync();

        selection.Kind = ReportPeriodKind.ThisYear;
        await vm.ReloadTask;

        Assert.Equal([ReportPeriod.ThisMonth, ReportPeriod.ThisYear], agent.Filters.Select(f => f.Period).ToArray());
    }

    [Fact]
    public async Task TheReloadIsDoneWhenTheAgentHasAnswered_NotBefore()
    {
        var agent     = new FakeReportAgent { Manual = true };
        var selection = Selection();
        var vm        = new DrainByCategoryViewModel(agent, selection);
        var first     = vm.LoadAsync();
        agent.Pending[0].SetResult(FakeReportAgent.Answer());
        await first;

        selection.Kind = ReportPeriodKind.LastMonth;

        Assert.False(vm.ReloadTask.IsCompleted);
        agent.Pending[1].SetResult(FakeReportAgent.Answer(ReportsViewModelTests.Eur()));
        await vm.ReloadTask;
        Assert.Single(vm.Currencies);
    }

    [Fact]
    public async Task ARangeThatIsNotApplied_DoesNotLoadTheReportAgain()
    {
        var agent     = new FakeReportAgent();
        var selection = Selection();
        selection.Kind = ReportPeriodKind.Custom;
        selection.From = new DateTime(2026, 3, 5);
        selection.To   = new DateTime(2026, 4, 6);
        var vm = new DrainByCategoryViewModel(agent, selection);
        await vm.LoadAsync();

        selection.From = new DateTime(2026, 5, 1);   // after the end
        await vm.ReloadTask;

        Assert.Single(agent.Filters);
    }

    [Fact]
    public async Task AReportThatIsDisposed_DoesNotLoadAgain()
    {
        var agent     = new FakeReportAgent();
        var selection = Selection();
        var vm        = new DrainByCategoryViewModel(agent, selection);
        await vm.LoadAsync();

        vm.Dispose();
        selection.Kind = ReportPeriodKind.AllTime;
        await vm.ReloadTask;

        Assert.Single(agent.Filters);
    }

    [Fact]
    public async Task TheReportShowsTheNewResult_WhenThePeriodChanges()
    {
        var agent     = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var selection = Selection();
        var vm        = new DrainByCategoryViewModel(agent, selection);
        await vm.LoadAsync();
        Assert.Single(vm.Currencies);

        agent.Spending = [];
        selection.Kind = ReportPeriodKind.LastMonth;
        await vm.ReloadTask;

        Assert.Empty(vm.Currencies);
        Assert.True(vm.IsEmpty);
    }

    // ── what an empty report says ───────────────────────────────────────────────────────

    [Fact]
    public void AnEmptyReport_SaysThereIsNothingInThePeriod_UnlessThePeriodIsAllTime()
    {
        var selection = Selection();
        var drain     = new DrainByCategoryViewModel(new FakeReportAgent(), selection);
        var gain      = new GainByPayerViewModel(new FakeReportAgent(), selection);

        Assert.Equal("No expenses in this period.", drain.EmptyText);
        Assert.Equal("No income in this period.", gain.EmptyText);

        selection.Kind = ReportPeriodKind.AllTime;

        Assert.Equal("No expenses yet.", drain.EmptyText);
        Assert.Equal("No income yet.", gain.EmptyText);
    }

    [Fact]
    public void TheViewIsToldWhenTheEmptyTextChanges()
    {
        var selection = Selection();
        var vm        = new DrainByPlaceViewModel(new FakeReportAgent(), selection);
        var told      = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => told.Add(e.PropertyName);

        selection.Kind = ReportPeriodKind.AllTime;

        Assert.Contains(nameof(ReportViewModelBase.EmptyText), told);
    }

    // ── the window ──────────────────────────────────────────────────────────────────────

    private static async Task<(MainViewModel Vm, FakeReportAgent Agent, TestDatabase Db)> CreateAsync()
    {
        var db    = new TestDatabase();
        var agent = new FakeReportAgent();
        var vm    = db.CreateMainViewModel(reports: agent, time: new StillClock(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero)));
        await vm.LoadAsync();
        return (vm, agent, db);
    }

    [Fact]
    public async Task EveryReportOpensWithTheCurrentMonth()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);
        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);
        await vm.OpenGainByPayerCommand.ExecuteAsync(null);

        Assert.Equal(4, agent.Filters.Count);
        Assert.All(agent.Filters, f => Assert.Equal(ReportPeriod.ThisMonth, f.Period));
    }

    [Fact]
    public async Task TheChosenPeriodStaysWhenAnotherReportIsOpened()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        ((ReportViewModelBase)vm.CurrentPage!).Period.Kind = ReportPeriodKind.Last3Months;

        await vm.OpenGainByPayerCommand.ExecuteAsync(null);

        var gain = Assert.IsType<GainByPayerViewModel>(vm.CurrentPage);
        Assert.Equal(ReportPeriodKind.Last3Months, gain.Period.Kind);
        Assert.Equal(ReportPeriod.Last3Months, agent.Filters.Last().Period);
    }

    [Theory]
    [InlineData(0)]   // drain by category
    [InlineData(1)]   // drain by place
    [InlineData(2)]   // gain by category
    [InlineData(3)]   // gain by payer
    public async Task EveryReportOpensWithThePeriodThatWasChosen(int which)
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        ((ReportViewModelBase)vm.CurrentPage!).Period.Kind = ReportPeriodKind.Last3Months;
        await ((ReportViewModelBase)vm.CurrentPage!).ReloadTask;
        agent.Filters.Clear();

        await (which switch
        {
            0 => vm.OpenDrainByCategoryCommand.ExecuteAsync(null),
            1 => vm.OpenDrainByPlaceCommand.ExecuteAsync(null),
            2 => vm.OpenGainByCategoryCommand.ExecuteAsync(null),
            _ => vm.OpenGainByPayerCommand.ExecuteAsync(null),
        });

        Assert.Equal(ReportPeriod.Last3Months, Assert.Single(agent.Filters).Period);
        Assert.Equal(ReportPeriodKind.Last3Months, ((ReportViewModelBase)vm.CurrentPage!).Period.Kind);
    }

    [Fact]
    public async Task TheOpenReportLoadsAgain_WhenThePeriodChanges()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);
        var report = (ReportViewModelBase)vm.CurrentPage!;

        report.Period.Kind = ReportPeriodKind.ThisYear;
        await report.ReloadTask;

        Assert.Equal([ReportPeriod.ThisMonth, ReportPeriod.ThisYear], agent.Filters.Select(f => f.Period).ToArray());
    }

    [Fact]
    public async Task TheReportsOfThePastDoNotLoadAgain_WhenThePeriodChanges()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var first = (ReportViewModelBase)vm.CurrentPage!;
        await vm.OpenGainByPayerCommand.ExecuteAsync(null);
        var second = (ReportViewModelBase)vm.CurrentPage!;
        var before = agent.Filters.Count;

        second.Period.Kind = ReportPeriodKind.AllTime;
        await second.ReloadTask;
        await first.ReloadTask;

        Assert.Equal(before + 1, agent.Filters.Count);   // only the open report loaded again
    }

    [Fact]
    public async Task ThePeriodIsThatOfTheClockOfTheWindow()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = (ReportViewModelBase)vm.CurrentPage!;

        report.Period.Kind = ReportPeriodKind.Last3Months;

        var from = new DateTime(2026, 12, 15).ToString("d MMM yyyy", System.Globalization.CultureInfo.CurrentCulture);
        Assert.StartsWith(from, report.Period.Description);
    }
}
