using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The choice of the period in the header of each of the four reports (#86).</summary>
public class ReportPeriodInReportsViewTests
{
    private static ReportPeriodSelection Selection() =>
        new(new StillClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));

    private static (Control View, ReportViewModelBase Vm) Create(int which, FakeReportAgent agent, ReportPeriodSelection selection) => which switch
    {
        0 => (new DrainByCategoryView(), new DrainByCategoryViewModel(agent, selection)),
        1 => (new DrainByPlaceView(),    new DrainByPlaceViewModel(agent, selection)),
        2 => (new GainByCategoryView(),  new GainByCategoryViewModel(agent, selection)),
        _ => (new GainByPayerView(),     new GainByPayerViewModel(agent, selection)),
    };

    private static async Task<(Control View, ReportViewModelBase Vm, FakeReportAgent Agent, ReportPeriodSelection Selection)> ShowAsync(int which)
    {
        var agent     = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var selection = Selection();
        var (view, vm) = Create(which, agent, selection);
        view.DataContext = vm;
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        return (view, vm, agent, selection);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task EveryReportShowsTheChoiceOfThePeriod_OfItsOwnSelection(int which) => UiTest.Run(async () =>
    {
        var (view, vm, _, selection) = await ShowAsync(which);

        var period = Assert.Single(view.GetVisualDescendants().OfType<ReportPeriodView>());
        Assert.Same(vm, period.DataContext);   // it speaks to the report, which says what it counts
        Assert.Same(selection, vm.Period);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task TheChipOfAnotherPeriod_LoadsTheReportAgainForIt(int which) => UiTest.Run(async () =>
    {
        var (view, vm, agent, _) = await ShowAsync(which);
        var chip = view.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("periodChip") && (b.Content as string) == "Last month");

        chip.Command!.Execute(chip.CommandParameter);
        await vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([ReportPeriod.ThisMonth, ReportPeriod.LastMonth], agent.Filters.Select(f => f.Period).ToArray());
    });

    [Fact]
    public Task TheEmptyTextFollowsThePeriod() => UiTest.Run(async () =>
    {
        var agent     = new FakeReportAgent();
        var selection = Selection();
        var vm        = new DrainByPlaceViewModel(agent, selection);
        var view      = new DrainByPlaceView { DataContext = vm };
        new Window { Content = view, Width = 1000, Height = 800 }.Show();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        var text = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "EmptyReportText");
        Assert.Equal("No expenses in this period.", text.Text);

        selection.Kind = ReportPeriodKind.AllTime;
        await vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("No expenses yet.", text.Text);
    });

    [Fact]
    public Task TheCheckboxOfTheReportsByCategoryIsStillThere() => UiTest.Run(async () =>
    {
        var (view, _, _, _) = await ShowAsync(0);

        Assert.Single(view.GetVisualDescendants().OfType<CheckBox>(), c => c.Name == "GroupSubcategoriesBox");
    });
}
