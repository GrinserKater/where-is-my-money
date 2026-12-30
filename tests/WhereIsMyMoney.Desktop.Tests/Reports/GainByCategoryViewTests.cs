using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report "Gain · By category" as the user sees it (#93).</summary>
public class GainByCategoryViewTests
{
    private sealed record Shown(GainByCategoryView View, GainByCategoryViewModel Vm)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public List<T> All<T>(string cssClass) where T : Control =>
            View.GetVisualDescendants().OfType<T>().Where(c => c.Classes.Contains(cssClass)).ToList();

        public bool Visible(string name) =>
            View.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

        public string[] Texts(string cssClass) => All<TextBlock>(cssClass).Select(t => t.Text ?? "").ToArray();
    }

    private static async Task<Shown> ShowAsync(IReportAgent? agent = null)
    {
        agent ??= new FakeReportAgent { Spending = [ReportsViewModelTests.Eur(), ReportsViewModelTests.Chf()] };
        var vm     = new GainByCategoryViewModel(agent);
        var view   = new GainByCategoryView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        return new Shown(view, vm);
    }

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    [Fact]
    public Task TheReportHasATitle_AndTheCheckboxIsOffByDefault() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal("Gain · By category", s.Find<TextBlock>("ReportsTitle").Text);
        var box = s.Find<CheckBox>("GroupSubcategoriesBox");
        Assert.Equal("Group subcategories", box.Content);
        Assert.False(box.IsChecked);
    });

    [Fact]
    public Task EachCurrencyHasItsOwnTile_WithTheCategoriesTheirAmountsAndBars() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        Assert.Equal(["EUR", "CHF"], s.Texts("currencyCode"));
        Assert.Equal([Money(1500m), Money(40m)], s.Texts("currencyTotal"));
        Assert.Equal(2, s.All<Border>("currencyTile").Count);
        Assert.Equal(["Cars → Fuel", "No category", "Food"], s.Texts("tileRowName"));
        Assert.Equal([Money(1000m), Money(500m), Money(40m)], s.Texts("tileRowAmount"));
        Assert.Equal(3, s.All<ProgressBar>("tileRowBar").Count);
    });

    [Fact]
    public Task WithoutIncome_TheReportSaysSo() => UiTest.Run(async () =>
    {
        var s = await ShowAsync(new FakeReportAgent());

        Assert.True(s.Visible("EmptyReportText"));
        Assert.Equal("No income in this period.", s.Find<TextBlock>("EmptyReportText").Text);
        Assert.False(s.Visible("ReportErrorText"));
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
        var plain   = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Work → Bonus", Amount = 10m, Share = 1m }] };
        var grouped = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Work", Amount = 10m, Share = 1m }] };
        var agent = new GroupingAgent(plain, grouped);
        var s = await ShowAsync(agent);
        Assert.Equal(["Work → Bonus"], s.Texts("tileRowName"));

        s.Find<CheckBox>("GroupSubcategoriesBox").IsChecked = true;
        await s.Vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["Work"], s.Texts("tileRowName"));
        Assert.Equal([false, true], agent.Calls);
    });


    [Fact]
    public Task TheBarsOfTheReportOfGainArePaleGreen() => UiTest.Run(async () =>
    {
        var s = await ShowAsync();

        var bars = s.All<ProgressBar>("tileRowBar");
        Assert.NotEmpty(bars);
        Assert.All(bars, b => Assert.Equal(Avalonia.Media.Color.Parse("#6FCF97"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(b.Foreground).Color));
    });

    private sealed class GroupingAgent(CurrencyFacet plain, CurrencyFacet grouped) : IReportAgent
    {
        public List<bool> Calls { get; } = [];

        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCategoryAsync(ReportFilter filter, bool groupSubcategories)
        {
            Calls.Add(groupSubcategories);
            return Task.FromResult(FakeReportAgent.Answer(groupSubcategories ? grouped : plain));
        }

        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCategoryAsync(ReportFilter filter, bool groupSubcategories) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCounterpartyAsync(ReportFilter filter) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCounterpartyAsync(ReportFilter filter) => throw new NotSupportedException();

        public Task<WhereIsMyMoney.Shared.Results.Result<DaySpan?>> FetchTransactionDaysAsync(WhereIsMyMoney.Core.Models.TransactionType type, ReportFilter filter) => throw new NotSupportedException();

        public Task<WhereIsMyMoney.Shared.Results.Result<ReportRowTransactions>> FetchCategoryRowTransactionsAsync(ReportFilter filter, WhereIsMyMoney.Core.Models.TransactionType type, string currencyCode, Guid? categoryId, bool groupSubcategories, int skip, int take) => throw new NotSupportedException();

        public Task<WhereIsMyMoney.Shared.Results.Result<ReportRowTransactions>> FetchCounterpartyRowTransactionsAsync(ReportFilter filter, WhereIsMyMoney.Core.Models.TransactionType type, string currencyCode, Guid? counterpartyId, int skip, int take) => throw new NotSupportedException();


        public Task<WhereIsMyMoney.Shared.Results.Result<IReadOnlyList<BalanceFacet>>> FetchDrainVsGainAsync(ReportFilter filter) => throw new NotSupportedException();


        public Task<WhereIsMyMoney.Shared.Results.Result<DaySpan?>> FetchDrainVsGainDaysAsync(ReportFilter filter) => throw new NotSupportedException();
    }
}
