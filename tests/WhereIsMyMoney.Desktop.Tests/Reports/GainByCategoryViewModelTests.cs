using System.Globalization;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report "Gain · By category" (#93): the income by category, a tile per currency.</summary>
public class GainByCategoryViewModelTests
{
    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    [Fact]
    public void TheReportIsCalledGainByCategory() =>
        Assert.Equal("Gain · By category", new GainByCategoryViewModel(new FakeReportAgent()).Title);

    [Fact]
    public void AnEmptyReportOfIncome_SaysThereIsNoIncomeYet() =>
        Assert.Equal("No income in this period.", new GainByCategoryViewModel(new FakeReportAgent()).EmptyText);

    [Fact]
    public void TheReportSharesTheBehaviourOfTheCheckboxWithTheReportOfDrain() =>
        Assert.IsAssignableFrom<CategoryReportViewModelBase>(new GainByCategoryViewModel(new FakeReportAgent()));

    [Fact]
    public async Task LoadingAsksForTheIncome_NotForTheSpending()
    {
        var agent = new FakeReportAgent();
        var vm    = new GainByCategoryViewModel(agent);

        await vm.LoadAsync();

        Assert.Equal([false], agent.GainCalls);
        Assert.Empty(agent.Calls);
        Assert.Equal(0, agent.CounterpartyCalls);
    }

    [Fact]
    public async Task EachCurrencyHasATileWithTheCategoriesAndTheirFigures()
    {
        var vm = new GainByCategoryViewModel(new FakeReportAgent { Spending = [ReportsViewModelTests.Eur(), ReportsViewModelTests.Chf()] });

        await vm.LoadAsync();

        Assert.Equal(["EUR", "CHF"], vm.Currencies.Select(c => c.CurrencyCode).ToArray());
        Assert.Equal([Money(1500m), Money(40m)], vm.Currencies.Select(c => c.TotalDisplay).ToArray());
        Assert.Equal(["Cars → Fuel", "No category"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public async Task NothingIsSaidAboutAnEmptyReport_UntilItIsLoaded()
    {
        var vm = new GainByCategoryViewModel(new FakeReportAgent());
        Assert.False(vm.IsEmpty);

        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task AFailureShowsAMessage_AndNoWrongFigures()
    {
        var agent = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var vm    = new GainByCategoryViewModel(agent);
        await vm.LoadAsync();

        agent.Fail = true;
        await vm.LoadAsync();

        Assert.Equal("Failed to load the report. Please try again.", vm.Error);
        Assert.Empty(vm.Currencies);
    }

    [Fact]
    public async Task SubcategoriesAreNotGroupedByDefault()
    {
        var agent = new FakeReportAgent();
        var vm    = new GainByCategoryViewModel(agent);

        await vm.LoadAsync();

        Assert.False(vm.GroupSubcategories);
        Assert.Equal([false], agent.GainCalls);
    }

    [Fact]
    public async Task TheCheckboxMakesTheReportAskForTheGroupedOrThePlainRows()
    {
        var agent = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var vm    = new GainByCategoryViewModel(agent);
        await vm.LoadAsync();

        vm.GroupSubcategories = true;
        await vm.ReloadTask;
        vm.GroupSubcategories = false;
        await vm.ReloadTask;

        Assert.Equal([false, true, false], agent.GainCalls);
        Assert.Empty(agent.Calls);
    }

    [Fact]
    public async Task TheRowsFollowTheCheckbox()
    {
        var plain   = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Work → Bonus", Amount = 10m, Share = 1m }] };
        var grouped = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Work", Amount = 10m, Share = 1m }] };
        var vm      = new GainByCategoryViewModel(new GroupingAgent(plain, grouped));
        await vm.LoadAsync();
        Assert.Equal(["Work → Bonus"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());

        vm.GroupSubcategories = true;
        await vm.ReloadTask;

        Assert.Equal(["Work"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public async Task TheReloadTask_IsDoneOnlyWhenTheReloadIsDone()
    {
        var agent = new FakeReportAgent { Manual = true };
        var vm    = new GainByCategoryViewModel(agent);

        vm.GroupSubcategories = true;

        Assert.False(vm.ReloadTask.IsCompleted);
        agent.Pending[0].SetResult(FakeReportAgent.Answer(ReportsViewModelTests.Eur()));
        await vm.ReloadTask;
        Assert.Single(vm.Currencies);
    }

    [Fact]
    public async Task AnAnswerThatArrivesLate_DoesNotReplaceTheNewerOne()
    {
        var agent = new FakeReportAgent { Manual = true };
        var vm    = new GainByCategoryViewModel(agent);
        var first = vm.LoadAsync();
        vm.GroupSubcategories = true;
        var grouped = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Grouped", Amount = 10m, Share = 1m }] };
        var plain   = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Plain", Amount = 10m, Share = 1m }] };

        agent.Pending[1].SetResult(FakeReportAgent.Answer(grouped));
        await vm.ReloadTask;
        agent.Pending[0].SetResult(FakeReportAgent.Answer(plain));
        await first;

        Assert.Equal(["Grouped"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());
    }

    private sealed class GroupingAgent(CurrencyFacet plain, CurrencyFacet grouped) : IReportAgent
    {
        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCategoryAsync(ReportFilter filter, bool groupSubcategories) =>
            Task.FromResult(FakeReportAgent.Answer(groupSubcategories ? grouped : plain));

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
