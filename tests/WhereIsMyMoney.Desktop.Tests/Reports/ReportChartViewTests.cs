using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiveChartsCore.SkiaSharpView.Avalonia;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The switch "List | Chart" and the chart in the cards of the reports (#91), as the user sees them.</summary>
public class ReportChartViewTests
{
    private sealed record Shown(Control View, ReportViewModelBase Vm, Window Window)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public List<T> All<T>(string cssClass) where T : Control =>
            View.GetVisualDescendants().OfType<T>().Where(c => c.Classes.Contains(cssClass)).ToList();

        public int Visible<T>(string cssClass) where T : Control => All<T>(cssClass).Count(c => c.IsEffectivelyVisible);

        public void Click(string name)
        {
            var button = Find<Button>(name);
            button.Focus();
            button.Command!.Execute(button.CommandParameter);
            Dispatcher.UIThread.RunJobs();
        }
    }

    public static TheoryData<string> Reports =>
    [
        nameof(DrainByCategoryViewModel),
        nameof(DrainByPlaceViewModel),
        nameof(GainByCategoryViewModel),
        nameof(GainByPayerViewModel),
    ];

    private static CurrencyFacet Eur() => new()
    {
        CurrencyCode = "EUR",
        Total        = 1500m,
        Rows         =
        [
            new FacetRow { Id = Guid.CreateVersion7(), Name = "Lidl", Amount = 1000m, Share = 2m / 3m },
            new FacetRow { Id = null, Name = FacetRow.NoPayeeName, Amount = 500m, Share = 1m / 3m },
        ],
    };

    private static CurrencyFacet Chf() => new()
    {
        CurrencyCode = "CHF",
        Total        = 40m,
        Rows         = [new FacetRow { Id = Guid.CreateVersion7(), Name = "Migros", Amount = 40m, Share = 1m }],
    };

    private static async Task<Shown> ShowAsync(string report, ReportDisplay? display = null, params CurrencyFacet[] facets)
    {
        var agent   = new FakeReportAgent { Spending = facets.Length == 0 ? [Eur(), Chf()] : facets };
        display   ??= new ReportDisplay();
        (Control view, ReportViewModelBase vm) = report switch
        {
            nameof(DrainByCategoryViewModel) => Make(new DrainByCategoryViewModel(agent, null, null, display), new DrainByCategoryView()),
            nameof(DrainByPlaceViewModel)    => Make(new DrainByPlaceViewModel(agent, null, null, display), new DrainByPlaceView()),
            nameof(GainByCategoryViewModel)  => Make(new GainByCategoryViewModel(agent, null, null, display), new GainByCategoryView()),
            nameof(GainByPayerViewModel)     => Make(new GainByPayerViewModel(agent, null, null, display), new GainByPayerView()),
            _ => throw new ArgumentOutOfRangeException(nameof(report)),
        };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        return new Shown(view, vm, window);

        static (Control, ReportViewModelBase) Make(ReportViewModelBase vm, Control view)
        {
            view.DataContext = vm;
            return (view, vm);
        }
    }

    // ── the switch ──────────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Reports))]
    public Task EveryReport_HasTheSwitch_WithTheListChosen(string report) => UiTest.Run(async () =>
    {
        var s = await ShowAsync(report);

        var list  = s.Find<Button>("ListModeButton");
        var chart = s.Find<Button>("ChartModeButton");
        Assert.Equal("List", list.Content);
        Assert.Equal("Chart", chart.Content);
        Assert.True(list.IsEffectivelyVisible);
        Assert.True(chart.IsEffectivelyVisible);
        Assert.Contains("selected", list.Classes);
        Assert.DoesNotContain("selected", chart.Classes);
    });

    [Theory]
    [MemberData(nameof(Reports))]
    public Task TheChartButton_ShowsTheChartInEveryCard_InPlaceOfTheRows(string report) => UiTest.Run(async () =>
    {
        var s = await ShowAsync(report);
        Assert.Equal(3, s.Visible<StackPanel>("tileRow"));
        Assert.Equal(0, s.Visible<CartesianChart>("tileChart"));

        s.Click("ChartModeButton");

        Assert.Equal(2, s.Visible<CartesianChart>("tileChart"));
        Assert.Equal(0, s.Visible<StackPanel>("tileRow"));
        Assert.Contains("selected", s.Find<Button>("ChartModeButton").Classes);
        Assert.DoesNotContain("selected", s.Find<Button>("ListModeButton").Classes);
    });

    [Theory]
    [MemberData(nameof(Reports))]
    public Task TheListButton_ShowsTheRowsAgain(string report) => UiTest.Run(async () =>
    {
        var s = await ShowAsync(report);
        s.Click("ChartModeButton");

        s.Click("ListModeButton");

        Assert.Equal(3, s.Visible<StackPanel>("tileRow"));
        Assert.Equal(0, s.Visible<CartesianChart>("tileChart"));
        Assert.Contains("selected", s.Find<Button>("ListModeButton").Classes);
    });

    [Fact]
    public Task AChoiceMadeElsewhere_ShowsInTheReport_AndTheSwitchFollowsIt() => UiTest.Run(async () =>
    {
        var display = new ReportDisplay();
        var s       = await ShowAsync(nameof(DrainByPlaceViewModel), display);

        display.ShowChartCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, s.Visible<CartesianChart>("tileChart"));
        Assert.Contains("selected", s.Find<Button>("ChartModeButton").Classes);
    });

    [Fact]
    public Task AReportOpenedAfterTheChoice_ShowsTheChartRightAway() => UiTest.Run(async () =>
    {
        var display = new ReportDisplay();
        display.ShowChartCommand.Execute(null);

        var s = await ShowAsync(nameof(GainByPayerViewModel), display);

        Assert.Equal(2, s.Visible<CartesianChart>("tileChart"));
        Assert.Equal(0, s.Visible<StackPanel>("tileRow"));
        Assert.Contains("selected", s.Find<Button>("ChartModeButton").Classes);
    });

    // ── the chart ───────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheChartOfACard_DrawsTheSeriesAndTheAxesOfItsCard_AndTakesItsHeight() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(nameof(DrainByPlaceViewModel));
        s.Click("ChartModeButton");

        var charts = s.All<CartesianChart>("tileChart");

        var eur = ((CurrencyReportViewModelBase)s.Vm).Currencies[0].Chart!;
        var chf = ((CurrencyReportViewModelBase)s.Vm).Currencies[1].Chart!;
        Assert.Same(eur.Series, charts[0].Series);
        Assert.Same(eur.YAxes, charts[0].YAxes);
        Assert.Same(eur.XAxes, charts[0].XAxes);
        Assert.Equal(eur.Height, charts[0].Height);
        Assert.Equal(eur.DrawMargin, charts[0].DrawMargin);
        Assert.Same(chf.Series, charts[1].Series);
        Assert.Equal(chf.Height, charts[1].Height);
        Assert.True(eur.Height > chf.Height);
    });

    [Fact]
    public Task EveryTimeTheChartIsChosen_TheCardDrawsANewChart_SoThatItAnimatesAgain() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(nameof(DrainByPlaceViewModel));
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
    public Task TheCardKeepsItsHeader_InTheChartToo() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(nameof(DrainByPlaceViewModel));

        s.Click("ChartModeButton");

        Assert.Equal(2, s.Visible<TextBlock>("currencyCode"));
        Assert.Equal(2, s.Visible<TextBlock>("currencyTotal"));
    });

    [Fact]
    public Task WithNoData_TheSwitchIsStillThere_AndNoChartIsDrawn() => UiTest.Run(async () =>
    {
        var agent = new FakeReportAgent();
        var vm    = new DrainByPlaceViewModel(agent);
        var view  = new DrainByPlaceView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        vm.Display.ShowChartCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(view.GetVisualDescendants().OfType<CartesianChart>());
        Assert.True(view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ChartModeButton").IsEffectivelyVisible);
    });
}
