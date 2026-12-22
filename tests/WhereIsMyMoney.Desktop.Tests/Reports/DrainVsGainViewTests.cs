using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report "Drain vs Gain" as the user sees it (#96): the cards, the bars, the difference, the menu.</summary>
public class DrainVsGainViewTests
{
    private sealed record Shown(Window Window, DrainVsGainView View, DrainVsGainViewModel Vm, FakeReportAgent Agent)
    {
        public T Find<T>(string name) where T : Control => Window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public List<T> All<T>(string cssClass) where T : Control =>
            View.GetVisualDescendants().OfType<T>().Where(c => c.Classes.Contains(cssClass)).ToList();

        public bool Visible(string name) =>
            View.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

        public string[] Texts(string cssClass) => All<TextBlock>(cssClass).Select(t => t.Text ?? "").ToArray();

        public List<Border> Tiles => All<Border>("currencyTile");

        public Point Origin(Control control) => control.TranslatePoint(new Point(0, 0), View)!.Value;

        public void Settle()
        {
            for (var i = 0; i < 3; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Window.UpdateLayout();
            }
        }
    }

    private static BalanceFacet Card(string code, decimal spent, decimal received) =>
        new() { CurrencyCode = code, Spent = spent, Received = received };

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    private static async Task<Shown> ShowAsync(FakeReportAgent? agent = null, double width = 900)
    {
        agent ??= new FakeReportAgent { Balances = [Card("EUR", 200m, 50m), Card("CHF", 10m, 40m)] };
        var vm     = new DrainVsGainViewModel(agent);
        var view   = new DrainVsGainView { DataContext = vm };
        var window = new Window { Content = view, Width = width, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        var shown = new Shown(window, view, vm, agent);
        shown.Settle();
        return shown;
    }

    private static Color ColorOf(IBrush? brush) => Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;

    // ── the report ──────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheReportHasATitle_ThePeriod_AndTheFilters() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal("Drain vs Gain", s.Find<TextBlock>("ReportsTitle").Text);
        Assert.Single(s.View.GetVisualDescendants().OfType<ReportPeriodView>());
        Assert.Single(s.View.GetVisualDescendants().OfType<ReportFiltersView>());
        Assert.True(s.Visible("FilterToggleButton"));
    });

    [Fact]
    public Task EachCurrencyHasItsOwnCard_InTheOrderOfTheAgent() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal(2, s.Tiles.Count);
        Assert.Equal(["EUR", "CHF"], s.Texts("currencyCode"));
    });

    [Fact]
    public Task ACard_ShowsWhatWasSpent_WhatWasReceived_AndTheDifference() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal([Money(200m), Money(10m)], s.Texts("spentAmount"));
        Assert.Equal([Money(50m), Money(40m)],  s.Texts("receivedAmount"));
        Assert.Equal(["−" + Money(150m), "+" + Money(30m)], s.Texts("differenceAmount"));
        Assert.Equal(["Drain", "Gain", "Difference", "Drain", "Gain", "Difference"], s.Texts("balanceLabel"));
    });

    [Fact]
    public Task InACard_TheDrainComesFirst_ThenTheGain_ThenTheDifference() => UiTest.Run(async () =>
    {
        var s    = await ShowAsync();
        var tile = s.Tiles[0];

        T In<T>(string cssClass) where T : Control => tile.GetVisualDescendants().OfType<T>().Single(c => c.Classes.Contains(cssClass));

        var spent      = s.Origin(In<TextBlock>("spentAmount")).Y;
        var spentBar   = s.Origin(In<ProgressBar>("spentBar")).Y;
        var received   = s.Origin(In<TextBlock>("receivedAmount")).Y;
        var receivedBar = s.Origin(In<ProgressBar>("receivedBar")).Y;
        var difference = s.Origin(In<TextBlock>("differenceAmount")).Y;

        Assert.True(spent < spentBar && spentBar < received && received < receivedBar && receivedBar < difference);
    });

    [Fact]
    public Task TheBars_ShareOneScale_TheLargerFillsTheBar() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        var spent    = s.All<ProgressBar>("spentBar");
        var received = s.All<ProgressBar>("receivedBar");

        Assert.Equal([1.0, 0.25], spent.Select(b => b.Value).ToArray());
        Assert.Equal([0.25, 1.0], received.Select(b => b.Value).ToArray());
        Assert.All(spent.Concat(received), b => Assert.Equal(0.0, b.Minimum));
        Assert.All(spent.Concat(received), b => Assert.Equal(1.0, b.Maximum));
    });

    [Fact]
    public Task TheBarOfTheDrainIsPaleRed_TheBarOfTheGainPaleGreen() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.All(s.All<ProgressBar>("spentBar"),    b => Assert.Equal(Color.Parse("#E8808F"), ColorOf(b.Foreground)));
        Assert.All(s.All<ProgressBar>("receivedBar"), b => Assert.Equal(Color.Parse("#6FCF97"), ColorOf(b.Foreground)));
    });

    [Fact]
    public Task TheDifference_IsGreenWhenPositive_RedWhenNegative_AndPlainWhenZero() => UiTest.Run(async () =>
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 200m, 50m), Card("CHF", 10m, 40m), Card("PLN", 5m, 5m)] };
        var s     = await ShowAsync(agent);

        var colors = s.All<TextBlock>("differenceAmount").Select(t => ColorOf(t.Foreground)).ToArray();

        Assert.Equal([Color.Parse("#E8808F"), Color.Parse("#6FCF97"), Color.Parse("#F0F0F5")], colors);
    });

    [Fact]
    public Task AnEmptyBar_ForASideWithNothing() => UiTest.Run(async () =>
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 10m, 0m)] };
        var s     = await ShowAsync(agent);

        Assert.Equal(1.0, Assert.Single(s.All<ProgressBar>("spentBar")).Value);
        Assert.Equal(0.0, Assert.Single(s.All<ProgressBar>("receivedBar")).Value);
        Assert.Equal(Money(0m), Assert.Single(s.Texts("receivedAmount")));
    });

    // ── empty, failed ───────────────────────────────────────────────────────────────────

    [Fact]
    public Task WithNothingToCompare_TheReportSaysSo() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(new FakeReportAgent());

        Assert.True(s.Visible("EmptyReportText"));
        Assert.Equal("No expenses or income in this period.", s.Find<TextBlock>("EmptyReportText").Text);
        Assert.False(s.Visible("ReportErrorText"));
        Assert.Empty(s.Tiles);
    });

    [Fact]
    public Task AFailureShowsItsMessage() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(new FakeReportAgent { FailBalances = true });

        Assert.True(s.Visible("ReportErrorText"));
        Assert.Equal("Failed to load the report. Please try again.", s.Find<TextBlock>("ReportErrorText").Text);
        Assert.False(s.Visible("EmptyReportText"));
    });

    [Fact]
    public Task WithCards_NeitherTheEmptyTextNorTheErrorIsShown() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.False(s.Visible("EmptyReportText"));
        Assert.False(s.Visible("ReportErrorText"));
    });

    // ── the layout ──────────────────────────────────────────────────────────────────────

    private const double RoomLeftByTheMargins = 56;   // 28 px on each side

    [Fact]
    public Task InAWideWindow_TheCardsLieSideBySide_AndFillTheRow() => UiTest.Run(async () =>
    {
        var s     = await ShowAsync(width: 900);
        var tiles = s.Tiles;

        Assert.Equal(s.Origin(tiles[0]).Y, s.Origin(tiles[1]).Y);
        Assert.True(s.Origin(tiles[1]).X > s.Origin(tiles[0]).X);
        var room = 900 - RoomLeftByTheMargins;
        Assert.Equal(TileLayout.WidthFor(room), tiles[0].Bounds.Width, 3);
        Assert.Equal(room, tiles[0].Bounds.Width + TileLayout.Spacing + tiles[1].Bounds.Width, 3);
    });

    [Fact]
    public Task InANarrowWindow_TheCardsLieOneUnderTheOther() => UiTest.Run(async () =>
    {
        var s     = await ShowAsync(width: 500);
        var tiles = s.Tiles;

        Assert.True(s.Origin(tiles[1]).Y > s.Origin(tiles[0]).Y);
        Assert.Equal(s.Origin(tiles[0]).X, s.Origin(tiles[1]).X);
        Assert.Equal(500 - RoomLeftByTheMargins, tiles[0].Bounds.Width, 3);
        Assert.Equal(TileLayout.Spacing, s.Origin(tiles[1]).Y - s.Origin(tiles[0]).Y - tiles[0].Bounds.Height, 3);
    });

    [Fact]
    public Task WhenTheWindowIsResized_TheCardsFollow() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(width: 900);
        Assert.Equal(s.Origin(s.Tiles[0]).Y, s.Origin(s.Tiles[1]).Y);

        s.Window.Width = 500;
        s.Settle();

        Assert.True(s.Origin(s.Tiles[1]).Y > s.Origin(s.Tiles[0]).Y);
        Assert.Equal(500 - RoomLeftByTheMargins, s.Tiles[0].Bounds.Width, 3);
    });

    // ── the filters of the header ───────────────────────────────────────────────────────

    [Fact]
    public Task AChoiceInTheFilters_LoadsTheReportAgain() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();
        s.Vm.Filters.LoadTags([new Tag { Id = Guid.CreateVersion7(), Name = "work" }]);
        s.Vm.Filters.IsPanelOpen = true;
        s.Vm.Filters.IsTagsOpen  = true;
        Dispatcher.UIThread.RunJobs();
        var box = s.Window.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("tagBox"));

        box.IsChecked = true;
        await s.Vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, s.Agent.BalanceFilters.Count);
        Assert.False(s.Agent.BalanceFilters[1].Tags.IsEmpty);
    });

    // ── in the window ───────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheWindowShowsTheReportWithItsView() => UiTest.Run(() =>
    {
        var vm = new DrainVsGainViewModel(new FakeReportAgent());

        var view = new ViewLocator().Build(vm);

        Assert.IsType<DrainVsGainView>(view);
        return Task.CompletedTask;
    });
}
