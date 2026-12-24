using System.ComponentModel;
using System.Globalization;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The switch "List | Chart" of the reports (#91): the choice shared by all the reports, and the figures that the charts draw.</summary>
public class ReportDisplayTests
{
    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    private static List<string> Watch(ReportDisplay display)
    {
        var told = new List<string>();
        display.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        return told;
    }

    // ── the choice ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void ByDefault_TheListIsShown_NotTheChart()
    {
        var display = new ReportDisplay();

        Assert.True(display.IsList);
        Assert.False(display.IsChart);
    }

    [Fact]
    public void TheChartCommand_ShowsTheChart_InPlaceOfTheList()
    {
        var display = new ReportDisplay();

        display.ShowChartCommand.Execute(null);

        Assert.True(display.IsChart);
        Assert.False(display.IsList);
    }

    [Fact]
    public void TheListCommand_ShowsTheListAgain()
    {
        var display = new ReportDisplay();
        display.ShowChartCommand.Execute(null);

        display.ShowListCommand.Execute(null);

        Assert.True(display.IsList);
        Assert.False(display.IsChart);
    }

    [Fact]
    public void ASwitch_TellsTheViewAboutBothSides()
    {
        var display = new ReportDisplay();
        var told    = Watch(display);

        display.ShowChartCommand.Execute(null);

        Assert.Contains(nameof(ReportDisplay.IsChart), told);
        Assert.Contains(nameof(ReportDisplay.IsList), told);
    }

    [Fact]
    public void ChoosingWhatIsAlreadyShown_TellsNothing()
    {
        var display = new ReportDisplay();
        var told    = Watch(display);

        display.ShowListCommand.Execute(null);
        Assert.Empty(told);

        display.ShowChartCommand.Execute(null);
        told.Clear();
        display.ShowChartCommand.Execute(null);

        Assert.Empty(told);
    }

    // ── the reports ─────────────────────────────────────────────────────────────────────

    public static TheoryData<string> Reports =>
    [
        nameof(DrainByCategoryViewModel),
        nameof(DrainByPlaceViewModel),
        nameof(GainByCategoryViewModel),
        nameof(GainByPayerViewModel),
        nameof(DrainVsGainViewModel),
    ];

    private static ReportViewModelBase Report(string name, ReportDisplay? display)
    {
        var agent = new FakeReportAgent();
        return name switch
        {
            nameof(DrainByCategoryViewModel)  => new DrainByCategoryViewModel(agent, null, null, display),
            nameof(DrainByPlaceViewModel)     => new DrainByPlaceViewModel(agent, null, null, display),
            nameof(GainByCategoryViewModel)   => new GainByCategoryViewModel(agent, null, null, display),
            nameof(GainByPayerViewModel)      => new GainByPayerViewModel(agent, null, null, display),
            nameof(DrainVsGainViewModel)      => new DrainVsGainViewModel(agent, null, null, display),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    [Theory]
    [MemberData(nameof(Reports))]
    public void EveryReport_ShowsTheChoiceItIsGiven(string name)
    {
        var display = new ReportDisplay();
        using var report = Report(name, display);

        Assert.Same(display, report.Display);
    }

    [Theory]
    [MemberData(nameof(Reports))]
    public void AReportWithoutAChoice_HasItsOwn_ShowingTheList(string name)
    {
        using var report = Report(name, null);

        Assert.NotNull(report.Display);
        Assert.True(report.Display.IsList);
    }

    [Fact]
    public void TheReportsWithoutAChoice_DoNotShareOne()
    {
        using var first  = Report(nameof(DrainByPlaceViewModel), null);
        using var second = Report(nameof(DrainByPlaceViewModel), null);

        first.Display.ShowChartCommand.Execute(null);

        Assert.True(second.Display.IsList);
    }

    [Fact]
    public async Task TheChoice_IsSharedByAllTheReportsOfTheWindow_AndStaysWhenAnotherIsOpened()
    {
        using var db = new TestDatabase();
        var vm       = db.CreateMainViewModel();
        await vm.LoadAsync();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var chosen = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage).Display;
        chosen.ShowChartCommand.Execute(null);

        foreach (var open in new[]
                 {
                     vm.OpenDrainByPlaceCommand, vm.OpenGainByCategoryCommand, vm.OpenGainByPayerCommand,
                     vm.OpenDrainVsGainCommand, vm.OpenDrainByCategoryCommand,
                 })
        {
            await open.ExecuteAsync(null);

            var display = Assert.IsAssignableFrom<ReportViewModelBase>(vm.CurrentPage).Display;
            Assert.Same(chosen, display);
            Assert.True(display.IsChart);
        }
    }

    // ── the figures of the charts ───────────────────────────────────────────────────────

    [Fact]
    public async Task ARow_GivesTheChartItsAmount_AndALabelWithTheAmountAndThePercent()
    {
        var agent = new FakeReportAgent
        {
            Spending =
            [
                new CurrencyFacet
                {
                    CurrencyCode = "EUR",
                    Total        = 1500m,
                    Rows         =
                    [
                        new FacetRow { Id = Guid.CreateVersion7(), Name = "Lidl", Amount = 1000m, Share = 2m / 3m },
                        new FacetRow { Id = null, Name = FacetRow.NoPayeeName, Amount = 500m, Share = 1m / 3m },
                    ],
                },
            ],
        };
        using var vm = new DrainByPlaceViewModel(agent);

        await vm.LoadAsync();

        var rows = vm.Currencies[0].Rows;
        Assert.Equal([1000.0, 500.0], rows.Select(r => r.Amount));
        Assert.Equal(
            [$"{Money(1000m)} · 66.7%", $"{Money(500m)} · 33.3%"],
            rows.Select(r => r.ChartLabel));
    }

    [Fact]
    public async Task TheAmountOfARow_IsNotRounded()
    {
        var agent = new FakeReportAgent
        {
            Spending =
            [
                new CurrencyFacet
                {
                    CurrencyCode = "EUR",
                    Total        = 10.005m,
                    Rows         = [new FacetRow { Id = Guid.CreateVersion7(), Name = "Lidl", Amount = 10.005m, Share = 1m }],
                },
            ],
        };
        using var vm = new DrainByPlaceViewModel(agent);

        await vm.LoadAsync();

        Assert.Equal(10.005, Assert.Single(vm.Currencies[0].Rows).Amount, 6);
    }

    [Fact]
    public async Task ACardOfDrainVsGain_GivesTheChartTheTwoAmounts()
    {
        var agent = new FakeReportAgent { Balances = [new BalanceFacet { CurrencyCode = "EUR", Spent = 40.5m, Received = 60.25m }] };
        using var vm = new DrainVsGainViewModel(agent);

        await vm.LoadAsync();

        var card = Assert.Single(vm.Balances);
        Assert.Equal(40.5, card.SpentAmount, 6);
        Assert.Equal(60.25, card.ReceivedAmount, 6);
    }
}
