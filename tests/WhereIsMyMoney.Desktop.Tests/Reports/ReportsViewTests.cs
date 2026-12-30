using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report of spending by category as the user sees it (#84).</summary>
public class ReportsViewTests
{
    private sealed record Shown(DrainByCategoryView View, DrainByCategoryViewModel Vm)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public List<T> All<T>(string cssClass) where T : Control =>
            View.GetVisualDescendants().OfType<T>().Where(c => c.Classes.Contains(cssClass)).ToList();

        public bool Visible(string name) =>
            View.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

        public string[] Texts(string cssClass) => All<TextBlock>(cssClass).Select(t => t.Text ?? "").ToArray();
    }

    private static async Task<Shown> ShowAsync(IReportAgent? agent = null, bool load = true)
    {
        agent ??= new FakeReportAgent { Spending = [ReportsViewModelTests.Eur(), ReportsViewModelTests.Chf()] };
        var vm   = new DrainByCategoryViewModel(agent);
        var view = new DrainByCategoryView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        if (load)
            await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        return new Shown(view, vm);
    }

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    [Fact]
    public Task TheReportHasATitle_AndTheCheckboxIsOffByDefault() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal("Drain · By category", s.Find<TextBlock>("ReportsTitle").Text);
        var box = s.Find<CheckBox>("GroupSubcategoriesBox");
        Assert.Equal("Group subcategories", box.Content);
        Assert.False(box.IsChecked);
    });

    [Fact]
    public Task EachCurrencyHasItsOwnCard_WithItsCodeAndTotal() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal(["EUR", "CHF"], s.Texts("currencyCode"));
        Assert.Equal([Money(1500m), Money(40m)], s.Texts("currencyTotal"));
        Assert.Equal(2, s.All<Border>("currencyTile").Count);
    });

    [Fact]
    public Task EachRowShowsTheNameTheAmountThePercentageAndABar() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal(["Cars → Fuel", "No category", "Food"], s.Texts("tileRowName"));
        Assert.Equal([Money(1000m), Money(500m), Money(40m)], s.Texts("tileRowAmount"));
        var separator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        Assert.Equal([$"66{separator}7%", $"33{separator}3%", $"100{separator}0%"], s.Texts("tileRowPercent"));
        var bars = s.All<ProgressBar>("tileRowBar");
        Assert.Equal(3, bars.Count);
        Assert.All(bars, b => Assert.Equal((0d, 1d), (b.Minimum, b.Maximum)));
        Assert.Equal(2d / 3d, bars[0].Value, 10);
        Assert.Equal(1d / 3d, bars[1].Value, 10);
        Assert.Equal(1d, bars[2].Value);
    });

    [Fact]
    public Task WithoutSpending_TheReportSaysSo() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(new FakeReportAgent());

        Assert.True(s.Visible("EmptyReportText"));
        Assert.Equal("No expenses in this period.", s.Find<TextBlock>("EmptyReportText").Text);
        Assert.Empty(s.All<Border>("currencyTile"));
    });

    [Fact]
    public Task TheMessageGoesAway_WhenSpendingAppears() => UiTest.Run(async () =>
    {
        var agent = new FakeReportAgent();
        var s = await ShowAsync(agent);
        Assert.True(s.Visible("EmptyReportText"));

        agent.Spending = [ReportsViewModelTests.Eur()];
        await s.Vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.False(s.Visible("EmptyReportText"));
        Assert.Equal(2, s.Texts("tileRowName").Length);
    });

    [Fact]
    public Task WithSpending_ThereIsNoSuchMessage() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.False(s.Visible("EmptyReportText"));
        Assert.False(s.Visible("ReportErrorText"));
    });

    [Fact]
    public Task BeforeTheDataArrive_NothingIsSaidAboutAnEmptyReport() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(new FakeReportAgent(), load: false);

        Assert.False(s.Visible("EmptyReportText"));
        Assert.False(s.Visible("ReportErrorText"));
        await Task.CompletedTask;
    });

    [Fact]
    public Task AFailureShowsItsMessage() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(new FakeReportAgent { Fail = true });

        Assert.True(s.Visible("ReportErrorText"));
        Assert.Equal("Failed to load the report. Please try again.", s.Find<TextBlock>("ReportErrorText").Text);
        Assert.False(s.Visible("EmptyReportText"));
    });

    [Fact]
    public Task TheCheckbox_ChangesTheRowsOfTheReport() => UiTest.Run(async () =>
    {
        var plain   = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Cars → Fuel", Amount = 10m, Share = 1m }] };
        var grouped = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Cars", Amount = 10m, Share = 1m }] };
        var agent = new GroupingAgent(plain, grouped);
        var s = await ShowAsync(agent);
        Assert.Equal(["Cars → Fuel"], s.Texts("tileRowName"));

        s.Find<CheckBox>("GroupSubcategoriesBox").IsChecked = true;
        await s.Vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Cars"], s.Texts("tileRowName"));
        Assert.Equal([false, true], agent.Calls);
    });


    [Fact]
    public Task TheBarsOfTheReportOfDrainArePaleRed() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        var bars = s.All<ProgressBar>("tileRowBar");
        Assert.NotEmpty(bars);
        Assert.All(bars, b => Assert.Equal(Avalonia.Media.Color.Parse("#E8808F"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(b.Foreground).Color));
    });

    private sealed class GroupingAgent(CurrencyFacet plain, CurrencyFacet grouped) : IReportAgent
    {
        public List<bool> Calls { get; } = [];

        public Task<WhereIsMyMoney.Shared.Results.Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCategoryAsync(ReportFilter filter, bool groupSubcategories)
        {
            Calls.Add(groupSubcategories);
            return Task.FromResult(FakeReportAgent.Answer(groupSubcategories ? grouped : plain));
        }

        public Task<WhereIsMyMoney.Shared.Results.Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCategoryAsync(ReportFilter filter, bool groupSubcategories) =>
            throw new NotSupportedException();

        public Task<WhereIsMyMoney.Shared.Results.Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCounterpartyAsync(ReportFilter filter) =>
            throw new NotSupportedException();

        public Task<WhereIsMyMoney.Shared.Results.Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCounterpartyAsync(ReportFilter filter) =>
            throw new NotSupportedException();

        public Task<WhereIsMyMoney.Shared.Results.Result<DaySpan?>> FetchTransactionDaysAsync(WhereIsMyMoney.Core.Models.TransactionType type, ReportFilter filter) => throw new NotSupportedException();

        public Task<WhereIsMyMoney.Shared.Results.Result<ReportRowTransactions>> FetchCategoryRowTransactionsAsync(ReportFilter filter, WhereIsMyMoney.Core.Models.TransactionType type, string currencyCode, Guid? categoryId, bool groupSubcategories, int skip, int take) => throw new NotSupportedException();

        public Task<WhereIsMyMoney.Shared.Results.Result<ReportRowTransactions>> FetchCounterpartyRowTransactionsAsync(ReportFilter filter, WhereIsMyMoney.Core.Models.TransactionType type, string currencyCode, Guid? counterpartyId, int skip, int take) => throw new NotSupportedException();


        public Task<WhereIsMyMoney.Shared.Results.Result<IReadOnlyList<BalanceFacet>>> FetchDrainVsGainAsync(ReportFilter filter) => throw new NotSupportedException();


        public Task<WhereIsMyMoney.Shared.Results.Result<DaySpan?>> FetchDrainVsGainDaysAsync(ReportFilter filter) => throw new NotSupportedException();
    }
}
