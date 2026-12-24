using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiveChartsCore.SkiaSharpView.Avalonia;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The switch "List | Chart" and the chart in the cards of the report "Drain vs Gain" (#91), as the user sees them.</summary>
public class ReportBalanceChartViewTests
{
    private sealed record Shown(DrainVsGainView View, DrainVsGainViewModel Vm)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public List<T> All<T>(string cssClass) where T : Control =>
            View.GetVisualDescendants().OfType<T>().Where(c => c.Classes.Contains(cssClass)).ToList();

        public int Visible<T>(string cssClass) where T : Control => All<T>(cssClass).Count(c => c.IsEffectivelyVisible);

        public void Click(string name)
        {
            var button = Find<Button>(name);
            button.Command!.Execute(button.CommandParameter);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static BalanceFacet Card(string code, decimal spent, decimal received) =>
        new() { CurrencyCode = code, Spent = spent, Received = received };

    private static async Task<Shown> ShowAsync(ReportDisplay? display = null)
    {
        var agent  = new FakeReportAgent { Balances = [Card("EUR", 200m, 50m), Card("CHF", 10m, 40m)] };
        var vm     = new DrainVsGainViewModel(agent, null, null, display);
        var view   = new DrainVsGainView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        return new Shown(view, vm);
    }

    [Fact]
    public Task TheReport_HasTheSwitch_WithTheListChosen() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        var list  = s.Find<Button>("ListModeButton");
        var chart = s.Find<Button>("ChartModeButton");
        Assert.Equal("List", list.Content);
        Assert.Equal("Chart", chart.Content);
        Assert.True(list.IsEffectivelyVisible);
        Assert.True(chart.IsEffectivelyVisible);
        Assert.Contains("selected", list.Classes);
        Assert.DoesNotContain("selected", chart.Classes);
    });

    [Fact]
    public Task ByDefault_TheCardsShowTheBars_AndNoChart() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal(2, s.Visible<ProgressBar>("spentBar"));
        Assert.Equal(2, s.Visible<ProgressBar>("receivedBar"));
        Assert.Equal(2, s.Visible<TextBlock>("spentAmount"));
        Assert.Equal(0, s.Visible<CartesianChart>("tileChart"));
    });

    [Fact]
    public Task TheChartButton_ShowsTheChartInEveryCard_InPlaceOfTheBars() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        s.Click("ChartModeButton");

        Assert.Equal(2, s.Visible<CartesianChart>("tileChart"));
        Assert.Equal(0, s.Visible<ProgressBar>("spentBar"));
        Assert.Equal(0, s.Visible<ProgressBar>("receivedBar"));
        Assert.Equal(0, s.Visible<TextBlock>("spentAmount"));
        Assert.Equal(0, s.Visible<TextBlock>("receivedAmount"));
        Assert.Contains("selected", s.Find<Button>("ChartModeButton").Classes);
        Assert.DoesNotContain("selected", s.Find<Button>("ListModeButton").Classes);
    });

    [Fact]
    public Task TheCardKeepsItsCurrencyAndItsDifference_InTheChartToo() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        s.Click("ChartModeButton");

        Assert.Equal(2, s.Visible<TextBlock>("currencyCode"));
        Assert.Equal(2, s.Visible<TextBlock>("differenceAmount"));
    });

    [Fact]
    public Task TheListButton_ShowsTheBarsAgain() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();
        s.Click("ChartModeButton");

        s.Click("ListModeButton");

        Assert.Equal(2, s.Visible<ProgressBar>("spentBar"));
        Assert.Equal(2, s.Visible<TextBlock>("receivedAmount"));
        Assert.Equal(0, s.Visible<CartesianChart>("tileChart"));
        Assert.Contains("selected", s.Find<Button>("ListModeButton").Classes);
    });

    [Fact]
    public Task AReportOpenedAfterTheChoice_ShowsTheChartRightAway() => UiTest.Run(async () =>
    {
        var display = new ReportDisplay();
        display.ShowChartCommand.Execute(null);

        var s = await ShowAsync(display);

        Assert.Equal(2, s.Visible<CartesianChart>("tileChart"));
        Assert.Equal(0, s.Visible<ProgressBar>("spentBar"));
        Assert.Contains("selected", s.Find<Button>("ChartModeButton").Classes);
    });

    [Fact]
    public Task TheChartOfACard_DrawsTheSeriesAndTheAxesOfItsCard_AndTakesItsHeight() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();
        s.Click("ChartModeButton");

        var charts = s.All<CartesianChart>("tileChart");

        for (var i = 0; i < 2; i++)
        {
            var model = s.Vm.Balances[i].Chart!;
            Assert.Same(model.Series, charts[i].Series);
            Assert.Same(model.XAxes, charts[i].XAxes);
            Assert.Same(model.YAxes, charts[i].YAxes);
            Assert.Equal(model.Height, charts[i].Height);
            Assert.Equal(model.DrawMargin, charts[i].DrawMargin);
        }
    });

    [Fact]
    public Task EveryTimeTheChartIsChosen_TheCardDrawsANewChart_SoThatItAnimatesAgain() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();
        s.Click("ChartModeButton");
        var first = s.All<CartesianChart>("tileChart")[0];

        s.Click("ListModeButton");
        s.Click("ChartModeButton");

        var second = s.All<CartesianChart>("tileChart")[0];
        Assert.NotSame(first, second);
        Assert.NotSame(first.Series, second.Series);
        Assert.Equal(2, s.Visible<CartesianChart>("tileChart"));
    });

    [Fact]
    public Task AChoiceMadeElsewhere_ShowsInTheReport_AndTheSwitchFollowsIt() => UiTest.Run(async () =>
    {
        var display = new ReportDisplay();
        var s       = await ShowAsync(display);

        display.ShowChartCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, s.Visible<CartesianChart>("tileChart"));
        Assert.Contains("selected", s.Find<Button>("ChartModeButton").Classes);
    });
}
