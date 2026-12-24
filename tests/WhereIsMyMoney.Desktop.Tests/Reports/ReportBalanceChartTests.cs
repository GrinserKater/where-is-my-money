using System.Globalization;
using System.Reflection;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.Kernel;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Drawing.Geometries;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The chart of a card of the report "Drain vs Gain" (#91): two bars on one scale, and when a card has its chart.</summary>
public class ReportBalanceChartTests
{
    private static BalanceFacet Facet(decimal spent, decimal received) =>
        new() { CurrencyCode = "EUR", Spent = spent, Received = received };

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    private static ReportDisplay ChartDisplay()
    {
        var display = new ReportDisplay();
        display.ShowChartCommand.Execute(null);
        return display;
    }

    private static BalanceChart ChartOf(decimal spent, decimal received) =>
        new BalanceTileViewModel(Facet(spent, received), ChartDisplay()).Chart!;

    private static RowSeries<double?> Drain(BalanceChart chart) => Assert.IsType<RowSeries<double?>>(chart.Series[0]);

    private static RowSeries<double?> Gain(BalanceChart chart) => Assert.IsType<RowSeries<double?>>(chart.Series[1]);

    private static string LabelDrawnAt(BalanceChart chart, int index)
    {
        var entity = new ObservableValue(0);
        entity.MetaData!.EntityIndex = index;
        var point = new ChartPoint<double?, RoundedRectangleGeometry, LabelGeometry>(new ChartPoint(null!, Drain(chart), entity));
        return Drain(chart).DataLabelsFormatter(point);
    }

    private static void Close(SolidColorPaint paint) =>
        typeof(SkiaPaint).GetMethod("DisposeTask", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(paint, null);

    // ── the bars ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheChart_HasABarOfTheDrainAndABarOfTheGain_EachInItsOwnRow()
    {
        var chart = ChartOf(40.5m, 60.25m);

        Assert.Equal(2, chart.Series.Length);
        Assert.Equal([40.5, null], Drain(chart).Values!.ToArray());
        Assert.Equal([null, 60.25], Gain(chart).Values!.ToArray());
        Assert.True(Drain(chart).IgnoresBarPosition);
        Assert.True(Gain(chart).IgnoresBarPosition);
    }

    [Fact]
    public void ASideWithNothing_HasABarThatIsNotDrawnButItsLabelIs()
    {
        // the library draws nothing for a value of exactly zero, not even its label: the bar is the shortest one that it draws
        var chart = ChartOf(0m, 25m);

        Assert.Equal([BalanceChart.EmptyBar, null], Drain(chart).Values!.ToArray());
        Assert.Equal([null, 25.0], Gain(chart).Values!.ToArray());
        Assert.True(BalanceChart.EmptyBar > 0);
        Assert.True(BalanceChart.EmptyBar < 0.001);
        Assert.Equal(Money(0m), chart.LabelAt(0));
    }

    [Fact]
    public void TheAmounts_AreNotRounded()
    {
        var chart = ChartOf(10.005m, 20.0049m);

        Assert.Equal(10.005, Drain(chart).Values!.First()!.Value, 6);
        Assert.Equal(20.0049, Gain(chart).Values!.Last()!.Value, 6);
    }

    [Fact]
    public void TheBars_AreRedForTheDrain_AndGreenForTheGain()
    {
        var chart = ChartOf(1m, 2m);

        Assert.Equal(SKColor.Parse("#E8808F"), Assert.IsType<SolidColorPaint>(Drain(chart).Fill).Color);
        Assert.Equal(SKColor.Parse("#6FCF97"), Assert.IsType<SolidColorPaint>(Gain(chart).Fill).Color);
    }

    [Fact]
    public void TheNames_AreOnTheAxis_AsTheCardSaysThem_AndTheDrainIsOnTop()
    {
        var axis = Assert.Single(ChartOf(1m, 2m).YAxes);

        Assert.Equal(["Drain", "Gain"], axis.Labels);
        Assert.True(axis.IsInverted);
        Assert.Equal(1.0, axis.MinStep);
        Assert.True(axis.ForceStepToMin);
    }

    // ── the labels ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheLabelOfABar_IsItsAmount_AsTheCardSaysIt_WithNoPercent()
    {
        var chart = ChartOf(1520.5m, 6200m);

        Assert.Equal([Money(1520.5m), Money(6200m)], chart.Labels);
        Assert.Equal(Money(1520.5m), chart.LabelAt(0));
        Assert.Equal(Money(6200m), chart.LabelAt(1));
        Assert.Equal(string.Empty, chart.LabelAt(2));
        Assert.Equal(string.Empty, chart.LabelAt(-1));
    }

    [Fact]
    public void TheChartControl_AsksForTheLabelOfEveryBar_ByItsIndex()
    {
        var chart = ChartOf(1520.5m, 6200m);

        Assert.Equal(Money(1520.5m), LabelDrawnAt(chart, 0));
        Assert.Equal(Money(6200m), LabelDrawnAt(chart, 1));
        var gainPoint = new ChartPoint<double?, RoundedRectangleGeometry, LabelGeometry>(
            new ChartPoint(null!, Gain(chart), Index(1)));
        Assert.Equal(Money(6200m), Gain(chart).DataLabelsFormatter(gainPoint));

        static ObservableValue Index(int index)
        {
            var entity = new ObservableValue(0);
            entity.MetaData!.EntityIndex = index;
            return entity;
        }
    }

    [Fact]
    public void TheLabels_AreAtTheEndOfTheBars_InTheLightColour_AtTheSizeOfTheList()
    {
        var chart = ChartOf(1m, 2m);

        foreach (var series in new[] { Drain(chart), Gain(chart) })
        {
            Assert.Equal(DataLabelsPosition.End, series.DataLabelsPosition);
            Assert.Equal(13.0, series.DataLabelsSize);
            Assert.Equal(SKColor.Parse("#F0F0F5"), Assert.IsType<SolidColorPaint>(series.DataLabelsPaint).Color);
        }
        var axis = Assert.Single(chart.YAxes);
        Assert.Equal(13.0, axis.TextSize);
        Assert.Equal(SKColor.Parse("#F0F0F5"), Assert.IsType<SolidColorPaint>(axis.LabelsPaint).Color);
    }

    // ── the scale ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheBars_ShareOneScale_StartAtZero_AndLeaveRoomForTheLabelAfterTheLongest()
    {
        var axis = Assert.Single(ChartOf(200m, 50m).XAxes);

        Assert.False(axis.IsVisible);
        Assert.Equal(0.0, axis.MinLimit);
        Assert.Equal(420.0, axis.MaxLimit!.Value, 6);   // the larger of the two times 2.1
        Assert.Equal(420.0, Assert.Single(ChartOf(50m, 200m).XAxes).MaxLimit!.Value, 6);
    }

    [Fact]
    public void WithNothingOnEitherSide_TheScaleIsOneUnit_SoThatNoBarFillsIt()
    {
        var chart = ChartOf(0m, 0m);

        Assert.Equal(BalanceChart.EmptyScale, Assert.Single(chart.XAxes).MaxLimit!.Value);
        Assert.True(BalanceChart.EmptyScale > 1000 * BalanceChart.EmptyBar);
        Assert.Equal([BalanceChart.EmptyBar, null], Drain(chart).Values!.ToArray());
        Assert.Equal([null, BalanceChart.EmptyBar], Gain(chart).Values!.ToArray());
    }

    [Fact]
    public void TheChart_HasTheHeightOfTwoRows_AndTheBarsFillIt()
    {
        var chart = ChartOf(1m, 2m);

        Assert.Equal(68.0, chart.Height);
        Assert.Equal(Margin.Auto, chart.DrawMargin.Left);
        Assert.Equal(0f, chart.DrawMargin.Top);
        Assert.Equal(0f, chart.DrawMargin.Right);
        Assert.Equal(0f, chart.DrawMargin.Bottom);
    }

    // ── the font ────────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheTexts_AreInTheFontOfTheApplication() => UiTest.Run(() =>
    {
        var chart = ChartOf(1m, 2m);

        var names  = Assert.IsType<SolidColorPaint>(Assert.Single(chart.YAxes).LabelsPaint);
        var labels = Assert.IsType<SolidColorPaint>(Drain(chart).DataLabelsPaint);
        var gain   = Assert.IsType<SolidColorPaint>(Gain(chart).DataLabelsPaint);
        Assert.Equal("Manrope", names.SKTypeface?.FamilyName);
        Assert.Equal(400, names.SKTypeface?.FontWeight);
        Assert.Equal(500, labels.SKTypeface?.FontWeight);
        Assert.Equal(500, gain.SKTypeface?.FontWeight);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACloseChart_DoesNotTakeTheFontFromTheOthers() => UiTest.Run(() =>
    {
        // the library disposes the paints of a chart that is closed, and a paint disposes its typeface
        var closed = ChartOf(1m, 2m);
        var open   = ChartOf(1m, 2m);
        var openNames  = Assert.IsType<SolidColorPaint>(Assert.Single(open.YAxes).LabelsPaint);
        var openDrain  = Assert.IsType<SolidColorPaint>(Drain(open).DataLabelsPaint);
        var openGain   = Assert.IsType<SolidColorPaint>(Gain(open).DataLabelsPaint);

        Close(Assert.IsType<SolidColorPaint>(Assert.Single(closed.YAxes).LabelsPaint));
        Close(Assert.IsType<SolidColorPaint>(Drain(closed).DataLabelsPaint));
        Close(Assert.IsType<SolidColorPaint>(Gain(closed).DataLabelsPaint));

        Assert.Equal("Manrope", openNames.SKTypeface?.FamilyName);
        Assert.Equal(500, openDrain.SKTypeface?.FontWeight);
        Assert.Equal(500, openGain.SKTypeface?.FontWeight);
        Assert.NotSame(openDrain.SKTypeface, openGain.SKTypeface);
        return Task.CompletedTask;
    });

    // ── the life of the chart of a card ─────────────────────────────────────────────────

    [Fact]
    public void WithTheListChosen_ACardHasNoChart()
    {
        Assert.Null(new BalanceTileViewModel(Facet(1m, 2m), new ReportDisplay()).Chart);
    }

    [Fact]
    public void WithTheChartChosen_ACardHasItsChartAtOnce()
    {
        Assert.NotNull(new BalanceTileViewModel(Facet(1m, 2m), ChartDisplay()).Chart);
    }

    [Fact]
    public void ChoosingTheChart_GivesTheCardItsChart_AndTheViewIsTold()
    {
        var display = new ReportDisplay();
        var tile    = new BalanceTileViewModel(Facet(1m, 2m), display);
        var told    = new List<string>();
        tile.PropertyChanged += (_, e) => told.Add(e.PropertyName!);

        display.ShowChartCommand.Execute(null);

        Assert.NotNull(tile.Chart);
        Assert.Contains(nameof(BalanceTileViewModel.Chart), told);
    }

    [Fact]
    public void ChoosingTheList_TakesTheChartAway()
    {
        var display = ChartDisplay();
        var tile    = new BalanceTileViewModel(Facet(1m, 2m), display);

        display.ShowListCommand.Execute(null);

        Assert.Null(tile.Chart);
    }

    [Fact]
    public void EveryTimeTheChartIsChosen_TheCardGetsANewChart_SoThatItAnimatesAgain()
    {
        var display = ChartDisplay();
        var tile    = new BalanceTileViewModel(Facet(1m, 2m), display);
        var first   = tile.Chart;

        display.ShowListCommand.Execute(null);
        display.ShowChartCommand.Execute(null);

        Assert.NotNull(tile.Chart);
        Assert.NotSame(first, tile.Chart);
        Assert.NotSame(first!.Series, tile.Chart.Series);
        Assert.NotSame(first.YAxes, tile.Chart.YAxes);
    }

    [Fact]
    public void OneSwitch_ChangesTheChartOfTheCardOnce()
    {
        var display = new ReportDisplay();
        var tile    = new BalanceTileViewModel(Facet(1m, 2m), display);
        var changes = 0;
        tile.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(BalanceTileViewModel.Chart) ? 1 : 0;

        display.ShowChartCommand.Execute(null);
        Assert.Equal(1, changes);

        display.ShowListCommand.Execute(null);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void ADisposedCard_NoLongerFollowsTheChoice_AndLetsGoOfItsChart()
    {
        var display = new ReportDisplay();
        var tile    = new BalanceTileViewModel(Facet(1m, 2m), display);
        tile.Dispose();
        display.ShowChartCommand.Execute(null);
        Assert.Null(tile.Chart);

        var shown = new BalanceTileViewModel(Facet(1m, 2m), ChartDisplay());
        Assert.NotNull(shown.Chart);
        shown.Dispose();

        Assert.Null(shown.Chart);
    }

    [Fact]
    public async Task ALoadAgain_ReleasesTheCardsItReplaces()
    {
        var display = new ReportDisplay();
        using var vm = new DrainVsGainViewModel(new FakeReportAgent { Balances = [Facet(1m, 2m)] }, null, null, display);
        await vm.LoadAsync();
        var replaced = vm.Balances[0];

        await vm.LoadAsync();
        display.ShowChartCommand.Execute(null);

        Assert.Null(replaced.Chart);
        Assert.NotNull(vm.Balances[0].Chart);
    }

    [Fact]
    public async Task AClosedReport_ReleasesItsCards()
    {
        var display = new ReportDisplay();
        var vm      = new DrainVsGainViewModel(new FakeReportAgent { Balances = [Facet(1m, 2m)] }, null, null, display);
        await vm.LoadAsync();
        var card = vm.Balances[0];

        vm.Dispose();
        display.ShowChartCommand.Execute(null);

        Assert.Null(card.Chart);
    }

    [Fact]
    public async Task TheCardsOfTheReport_KnowTheChoiceOfTheReport()
    {
        var display = ChartDisplay();
        using var vm = new DrainVsGainViewModel(new FakeReportAgent { Balances = [Facet(40m, 60m)] }, null, null, display);

        await vm.LoadAsync();

        var card = Assert.Single(vm.Balances);
        Assert.Same(display, card.Display);
        Assert.NotNull(card.Chart);
        Assert.Equal([40.0, null], Drain(card.Chart!).Values!.ToArray());
    }
}
