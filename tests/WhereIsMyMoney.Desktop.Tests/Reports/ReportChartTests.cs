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

/// <summary>The chart of a card of a report (#91): the bars, their names and labels, the scale, the colour and the height.</summary>
public class ReportChartTests
{
    private static FacetRow Row(string name, decimal amount, decimal share) =>
        new() { Id = Guid.CreateVersion7(), Name = name, Amount = amount, Share = share };

    private static CurrencyFacet Eur() => new()
    {
        CurrencyCode = "EUR",
        Total        = 1500m,
        Rows         = [Row("Rent", 1000m, 2m / 3m), Row("Food", 400m, 4m / 15m), Row("Fun", 100m, 1m / 15m)],
    };

    private static async Task<CurrencyTileViewModel> TileAsync(CurrencyFacet facet)
    {
        IReportAgent agent = new FakeReportAgent { Spending = [facet] };
        var vm = new DrainByPlaceViewModel(agent, null, null, ChartDisplay());   // not disposed: the card is read after it
        await vm.LoadAsync();
        return vm.Currencies[0];
    }

    /// <summary>The choice of the reports with the chart chosen: only then a card has a chart.</summary>
    private static ReportDisplay ChartDisplay()
    {
        var display = new ReportDisplay();
        display.ShowChartCommand.Execute(null);
        return display;
    }

    private static TileChart ChartOf(CurrencyFacet facet) =>
        new CurrencyTileViewModel(facet, ChartDisplay(), TileChart.DrainColor).Chart!;

    private static RowSeries<double> BarsOf(TileChart chart) => Assert.IsType<RowSeries<double>>(Assert.Single(chart.Series));

    /// <summary>What the library does with a paint of a chart that is closed (the method is not public).</summary>
    private static void Close(SolidColorPaint paint) =>
        typeof(SkiaPaint).GetMethod("DisposeTask", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(paint, null);

    /// <summary>What the chart control asks for when it draws the label of the bar at <paramref name="index"/>.</summary>
    private static string LabelDrawnAt(TileChart chart, int index)
    {
        var entity = new ObservableValue(0);
        entity.MetaData!.EntityIndex = index;
        var point = new ChartPoint<double, RoundedRectangleGeometry, LabelGeometry>(new ChartPoint(null!, BarsOf(chart), entity));
        return BarsOf(chart).DataLabelsFormatter(point);
    }

    // ── the bars ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheChart_HasOneSeries_WithABarForEveryRow_InTheOrderOfTheRows()
    {
        var chart = ChartOf(Eur());

        Assert.Equal([1000.0, 400.0, 100.0], BarsOf(chart).Values!.ToArray());
    }

    [Fact]
    public void TheAmountsOfTheBars_AreNotRounded()
    {
        var facet = new CurrencyFacet { CurrencyCode = "EUR", Total = 10.005m, Rows = [Row("Lidl", 10.005m, 1m)] };

        Assert.Equal(10.005, BarsOf(ChartOf(facet)).Values!.Single(), 6);
    }

    [Fact]
    public void TheNames_AreOnTheAxisOfTheBars_AndTheLargestIsOnTop()
    {
        var chart = ChartOf(Eur());

        var axis = Assert.Single(chart.YAxes);
        Assert.Equal(["Rent", "Food", "Fun"], axis.Labels);
        Assert.True(axis.IsInverted);
    }

    [Fact]
    public void ALongName_IsCutOnTheAxis_WithADots_ButNotAShortOne()
    {
        var exactly  = new string('a', TileChart.MaxNameLength);
        var tooLong  = new string('b', TileChart.MaxNameLength + 1);
        var facet    = new CurrencyFacet
        {
            CurrencyCode = "EUR",
            Total        = 3m,
            Rows         = [Row(exactly, 1m, 0.4m), Row(tooLong, 1m, 0.3m), Row("Entertainment and recreational activities", 1m, 0.3m)],
        };

        var labels = Assert.Single(ChartOf(facet).YAxes).Labels!;

        Assert.Equal(exactly, labels[0]);
        Assert.Equal(new string('b', TileChart.MaxNameLength - 1) + "…", labels[1]);
        Assert.Equal("Entertainment and…", labels[2]);
        Assert.All(labels, l => Assert.True(l.Length <= TileChart.MaxNameLength));
    }

    [Fact]
    public void TheLabelOfABar_IsTheAmountAndThePercent_AsTheListSaysThem()
    {
        var tile = new CurrencyTileViewModel(Eur(), ChartDisplay(), TileChart.DrainColor);

        Assert.Equal(tile.Rows.Select(r => r.ChartLabel), tile.Chart!.Labels);
        Assert.Equal(3, tile.Chart!.Labels.Count);
    }

    [Fact]
    public void TheChartControl_AsksForTheLabelOfEveryBar_ByItsIndex()
    {
        var tile = new CurrencyTileViewModel(Eur(), ChartDisplay(), TileChart.DrainColor);

        for (var i = 0; i < tile.Rows.Count; i++)
            Assert.Equal(tile.Rows[i].ChartLabel, LabelDrawnAt(tile.Chart!, i));
    }

    [Fact]
    public void TheLabelOfABar_IsGivenByItsIndex()
    {
        var tile = new CurrencyTileViewModel(Eur(), ChartDisplay(), TileChart.DrainColor);

        Assert.Equal(tile.Rows[0].ChartLabel, tile.Chart!.LabelAt(0));
        Assert.Equal(tile.Rows[2].ChartLabel, tile.Chart!.LabelAt(2));
        Assert.Equal(string.Empty, tile.Chart!.LabelAt(3));
        Assert.Equal(string.Empty, tile.Chart!.LabelAt(-1));
    }

    [Fact]
    public void TheLabelOfABar_IsAtTheEndOfTheBar()
    {
        Assert.Equal(DataLabelsPosition.End, BarsOf(ChartOf(Eur())).DataLabelsPosition);
    }

    [Fact]
    public void TheAxisOfTheNames_ShowsTheNameOfEveryBar()
    {
        var axis = Assert.Single(ChartOf(Eur()).YAxes);

        Assert.Equal(1.0, axis.MinStep);
        Assert.True(axis.ForceStepToMin);
    }

    // ── the scale ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheMeasures_AreThoseOfTheDesign()
    {
        var chart = ChartOf(Eur());   // three bars, the longest is 1000

        Assert.Equal(34.0, TileChart.RowHeight);
        Assert.Equal(3 * 34.0, chart.Height);
        Assert.Equal(2100.0, Assert.Single(chart.XAxes).MaxLimit!.Value, 6);
        Assert.Equal(13.0, Assert.Single(chart.YAxes).TextSize);               // the size of the texts of the list
        Assert.Equal(13.0, BarsOf(chart).DataLabelsSize);
    }

    [Fact]
    public void TheBars_StartAtZero_AndLeaveRoomForTheLabelAfterTheLongestBar()
    {
        var axis = Assert.Single(ChartOf(Eur()).XAxes);

        Assert.False(axis.IsVisible);
        Assert.Equal(0.0, axis.MinLimit);
        Assert.Equal(1000.0 * TileChart.RoomForLabel, axis.MaxLimit!.Value, 6);
    }

    [Fact]
    public void WithNoRows_TheChartIsEmpty_AndTheScaleIsLeftToTheLibrary()
    {
        var chart = ChartOf(new CurrencyFacet { CurrencyCode = "EUR" });

        Assert.Empty(BarsOf(chart).Values!);
        Assert.Null(Assert.Single(chart.XAxes).MaxLimit);
        Assert.Equal(0.0, chart.Height);
    }

    [Fact]
    public void TheAxesAndTheLabels_AreInTheLightColourOfTheText()
    {
        var chart = ChartOf(Eur());

        var names  = Assert.IsType<SolidColorPaint>(Assert.Single(chart.YAxes).LabelsPaint);
        var labels = Assert.IsType<SolidColorPaint>(BarsOf(chart).DataLabelsPaint);
        Assert.Equal(SKColor.Parse("#F0F0F5"), names.Color);
        Assert.Equal(SKColor.Parse("#F0F0F5"), labels.Color);
    }

    [Fact]
    public void TheBars_FillTheWholeHeight_OnlyTheNamesTakeRoomOnTheLeft()
    {
        var margin = ChartOf(Eur()).DrawMargin;

        Assert.Equal(Margin.Auto, margin.Left);
        Assert.Equal(0f, margin.Top);
        Assert.Equal(0f, margin.Right);
        Assert.Equal(0f, margin.Bottom);
    }

    [Fact]
    public Task TheTexts_AreInTheFontOfTheApplication() => UiTest.Run(() =>
    {
        var chart = ChartOf(Eur());

        var names  = Assert.IsType<SolidColorPaint>(Assert.Single(chart.YAxes).LabelsPaint);
        var labels = Assert.IsType<SolidColorPaint>(BarsOf(chart).DataLabelsPaint);
        Assert.Equal("Manrope", names.SKTypeface?.FamilyName);
        Assert.Equal(400, names.SKTypeface?.FontWeight);     // regular, as the names in the list
        Assert.StartsWith("Manrope", labels.SKTypeface?.FamilyName);
        Assert.Equal(500, labels.SKTypeface?.FontWeight);    // medium
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACloseChart_DoesNotTakeTheFontFromTheOthers() => UiTest.Run(() =>
    {
        // the library disposes the paints of a chart that is closed, and a paint disposes its typeface: every chart has its own
        var closed = ChartOf(Eur());
        var open   = ChartOf(Eur());
        var closedNames  = Assert.IsType<SolidColorPaint>(Assert.Single(closed.YAxes).LabelsPaint);
        var closedLabels = Assert.IsType<SolidColorPaint>(BarsOf(closed).DataLabelsPaint);
        var openNames    = Assert.IsType<SolidColorPaint>(Assert.Single(open.YAxes).LabelsPaint);
        var openLabels   = Assert.IsType<SolidColorPaint>(BarsOf(open).DataLabelsPaint);

        Close(closedNames);
        Close(closedLabels);

        Assert.NotSame(closedNames.SKTypeface, openNames.SKTypeface);
        Assert.NotSame(closedLabels.SKTypeface, openLabels.SKTypeface);
        Assert.Equal("Manrope", openNames.SKTypeface?.FamilyName);
        Assert.Equal(400, openNames.SKTypeface?.FontWeight);
        Assert.Equal(500, openLabels.SKTypeface?.FontWeight);
        return Task.CompletedTask;
    });

    // ── the height ──────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(12)]
    public void TheHeight_GrowsWithTheNumberOfRows(int rows)
    {
        var facet = new CurrencyFacet
        {
            CurrencyCode = "EUR",
            Total        = rows,
            Rows         = Enumerable.Range(0, rows).Select(i => Row($"Row {i}", 1m, 1m / rows)).ToList(),
        };

        Assert.Equal(rows * TileChart.RowHeight, ChartOf(facet).Height);
    }

    // ── the colour ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheBars_TakeTheColourTheyAreGiven()
    {
        var drain = new CurrencyTileViewModel(Eur(), ChartDisplay(), TileChart.DrainColor).Chart!;
        var gain  = new CurrencyTileViewModel(Eur(), ChartDisplay(), TileChart.GainColor).Chart!;

        Assert.Equal(SKColor.Parse("#E8808F"), Assert.IsType<SolidColorPaint>(BarsOf(drain).Fill).Color);
        Assert.Equal(SKColor.Parse("#6FCF97"), Assert.IsType<SolidColorPaint>(BarsOf(gain).Fill).Color);
    }

    [Fact]
    public async Task TheSpendingReports_DrawRedBars_AndTheIncomeReports_GreenOnes()
    {
        var agent = new FakeReportAgent { Spending = [Eur()] };
        var red   = SKColor.Parse("#E8808F");
        var green = SKColor.Parse("#6FCF97");

        using var drainByCategory = new DrainByCategoryViewModel(agent, null, null, ChartDisplay());
        using var drainByPlace    = new DrainByPlaceViewModel(agent, null, null, ChartDisplay());
        using var gainByCategory  = new GainByCategoryViewModel(agent, null, null, ChartDisplay());
        using var gainByPayer     = new GainByPayerViewModel(agent, null, null, ChartDisplay());
        foreach (var report in new CurrencyReportViewModelBase[] { drainByCategory, drainByPlace, gainByCategory, gainByPayer })
            await report.LoadAsync();

        Assert.Equal(red,   ColourOf(drainByCategory));
        Assert.Equal(red,   ColourOf(drainByPlace));
        Assert.Equal(green, ColourOf(gainByCategory));
        Assert.Equal(green, ColourOf(gainByPayer));

        static SKColor ColourOf(CurrencyReportViewModelBase report) =>
            Assert.IsType<SolidColorPaint>(BarsOf(report.Currencies[0].Chart!).Fill).Color;
    }

    // ── the card ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheCard_KnowsTheChoiceOfTheReport()
    {
        var display = new ReportDisplay();
        using var vm = new DrainByPlaceViewModel(new FakeReportAgent { Spending = [Eur()] }, null, null, display);
        await vm.LoadAsync();

        Assert.Same(display, vm.Currencies[0].Display);
    }

    [Fact]
    public async Task TheChartOfACard_ShowsTheRowsOfTheCard()
    {
        var tile = await TileAsync(Eur());

        Assert.Equal(tile.Rows.Select(r => r.Amount), BarsOf(tile.Chart!).Values!);
    }

    // ── the life of the chart of a card ─────────────────────────────────────────────────

    [Fact]
    public void WithTheListChosen_ACardHasNoChart()
    {
        var tile = new CurrencyTileViewModel(Eur(), new ReportDisplay(), TileChart.DrainColor);

        Assert.Null(tile.Chart);
    }

    [Fact]
    public void WithTheChartChosen_ACardHasItsChartAtOnce()
    {
        var tile = new CurrencyTileViewModel(Eur(), ChartDisplay(), TileChart.DrainColor);

        Assert.NotNull(tile.Chart);
    }

    [Fact]
    public void ChoosingTheChart_GivesTheCardItsChart_AndTheViewIsTold()
    {
        var display = new ReportDisplay();
        var tile    = new CurrencyTileViewModel(Eur(), display, TileChart.DrainColor);
        var told    = new List<string>();
        tile.PropertyChanged += (_, e) => told.Add(e.PropertyName!);

        display.ShowChartCommand.Execute(null);

        Assert.NotNull(tile.Chart);
        Assert.Contains(nameof(CurrencyTileViewModel.Chart), told);
    }

    [Fact]
    public void OneSwitch_ChangesTheChartOfTheCardOnce()
    {
        var display = new ReportDisplay();
        var tile    = new CurrencyTileViewModel(Eur(), display, TileChart.DrainColor);
        var changes = 0;
        tile.PropertyChanged += (_, e) => changes += e.PropertyName == nameof(CurrencyTileViewModel.Chart) ? 1 : 0;

        display.ShowChartCommand.Execute(null);
        Assert.Equal(1, changes);

        display.ShowListCommand.Execute(null);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void AChartChosenLater_HasTheColourOfTheCard()
    {
        var display = new ReportDisplay();
        var tile    = new CurrencyTileViewModel(Eur(), display, TileChart.GainColor);

        display.ShowChartCommand.Execute(null);

        Assert.Equal(SKColor.Parse("#6FCF97"), Assert.IsType<SolidColorPaint>(BarsOf(tile.Chart!).Fill).Color);
    }

    [Fact]
    public void ChoosingTheList_TakesTheChartAway()
    {
        var display = ChartDisplay();
        var tile    = new CurrencyTileViewModel(Eur(), display, TileChart.DrainColor);

        display.ShowListCommand.Execute(null);

        Assert.Null(tile.Chart);
    }

    [Fact]
    public void EveryTimeTheChartIsChosen_TheCardGetsANewChart_SoThatItAnimatesAgain()
    {
        var display = ChartDisplay();
        var tile    = new CurrencyTileViewModel(Eur(), display, TileChart.DrainColor);
        var first   = tile.Chart;

        display.ShowListCommand.Execute(null);
        display.ShowChartCommand.Execute(null);

        Assert.NotNull(tile.Chart);
        Assert.NotSame(first, tile.Chart);
        Assert.NotSame(first!.Series, tile.Chart.Series);
        Assert.NotSame(first.YAxes, tile.Chart.YAxes);
    }

    [Fact]
    public void ChoosingTheChartAgain_WhenItIsShown_KeepsTheChart()
    {
        var display = ChartDisplay();
        var tile    = new CurrencyTileViewModel(Eur(), display, TileChart.DrainColor);
        var first   = tile.Chart;

        display.ShowChartCommand.Execute(null);

        Assert.Same(first, tile.Chart);
    }

    [Fact]
    public void ADisposedCard_NoLongerFollowsTheChoice()
    {
        var display = new ReportDisplay();
        var tile    = new CurrencyTileViewModel(Eur(), display, TileChart.DrainColor);
        var told    = new List<string>();
        tile.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        tile.Dispose();

        display.ShowChartCommand.Execute(null);

        Assert.Null(tile.Chart);
        Assert.Empty(told);
    }

    [Fact]
    public void ADisposedCard_LetsGoOfItsChart()
    {
        var tile = new CurrencyTileViewModel(Eur(), ChartDisplay(), TileChart.DrainColor);
        Assert.NotNull(tile.Chart);

        tile.Dispose();

        Assert.Null(tile.Chart);
    }

    [Fact]
    public async Task ALoadAgain_ReleasesTheCardsItReplaces()
    {
        var display = new ReportDisplay();
        using var vm = new DrainByPlaceViewModel(new FakeReportAgent { Spending = [Eur()] }, null, null, display);
        await vm.LoadAsync();
        var replaced = vm.Currencies[0];

        await vm.LoadAsync();
        display.ShowChartCommand.Execute(null);

        Assert.Null(replaced.Chart);
        Assert.NotNull(vm.Currencies[0].Chart);
    }

    [Fact]
    public async Task AClosedReport_ReleasesItsCards()
    {
        var display = new ReportDisplay();
        var vm      = new DrainByPlaceViewModel(new FakeReportAgent { Spending = [Eur()] }, null, null, display);
        await vm.LoadAsync();
        var card = vm.Currencies[0];

        vm.Dispose();
        display.ShowChartCommand.Execute(null);

        Assert.Null(card.Chart);
    }
}
