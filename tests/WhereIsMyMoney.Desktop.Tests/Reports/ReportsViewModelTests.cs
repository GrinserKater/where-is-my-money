using System.Globalization;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>A report agent that answers what the test says; with <see cref="Manual"/> every answer waits until the test gives it.</summary>
internal sealed class FakeReportAgent : IReportAgent
{
    public List<bool> Calls { get; } = [];

    /// <summary>The filter of every call, of every report, in the order of the calls.</summary>
    public List<ReportFilter> Filters { get; } = [];

    public IReadOnlyList<CurrencyFacet> Spending { get; set; } = [];

    public bool Fail { get; set; }

    public bool Manual { get; set; }

    public List<TaskCompletionSource<Result<IReadOnlyList<CurrencyFacet>>>> Pending { get; } = [];

    public int CounterpartyCalls { get; private set; }

    public List<bool> GainCalls { get; } = [];

    /// <summary>The days that the agent says the first and the last transaction fall on (null: there are no transactions).</summary>
    public DaySpan? Days { get; set; }

    /// <summary>The types that the days were asked for.</summary>
    public List<TransactionType> DaysCalls { get; } = [];

    /// <summary>The filter of every call for the days.</summary>
    public List<ReportFilter> DaysFilters { get; } = [];

    public bool FailDays { get; set; }

    public Task<Result<DaySpan?>> FetchTransactionDaysAsync(TransactionType type, ReportFilter filter)
    {
        DaysCalls.Add(type);
        DaysFilters.Add(filter);
        return Task.FromResult(FailDays
            ? Result<DaySpan?>.Failure(new InvalidOperationException("no"))
            : Result<DaySpan?>.Success(Days));
    }

    /// <summary>The transactions that the agent says make up a row (every row has the same ones); a request gets the page it asks for.</summary>
    public IReadOnlyList<Transaction> RowTransactions { get; set; } = [];

    /// <summary>What the agent says the transactions of a row add up to (null: what the transactions add up to).</summary>
    public decimal? RowTotal { get; set; }

    public bool FailRows { get; set; }

    /// <summary>Every request for the transactions of a row, in the order of the requests.</summary>
    public List<RowCall> RowCalls { get; } = [];

    internal sealed record RowCall(
        bool ByCategory, ReportFilter Filter, TransactionType Type, string CurrencyCode, Guid? Id, bool Grouped, int Skip, int Take);

    public Task<Result<ReportRowTransactions>> FetchCategoryRowTransactionsAsync(ReportFilter filter, TransactionType type, string currencyCode, Guid? categoryId, bool groupSubcategories, int skip, int take)
    {
        RowCalls.Add(new RowCall(true, filter, type, currencyCode, categoryId, groupSubcategories, skip, take));
        return Row(skip, take);
    }

    public Task<Result<ReportRowTransactions>> FetchCounterpartyRowTransactionsAsync(ReportFilter filter, TransactionType type, string currencyCode, Guid? counterpartyId, int skip, int take)
    {
        RowCalls.Add(new RowCall(false, filter, type, currencyCode, counterpartyId, false, skip, take));
        return Row(skip, take);
    }

    private Task<Result<ReportRowTransactions>> Row(int skip, int take) => Task.FromResult(FailRows
        ? Result<ReportRowTransactions>.Failure(new InvalidOperationException("no"))
        : Result<ReportRowTransactions>.Success(new ReportRowTransactions(
            RowTransactions.Skip(skip).Take(take).ToList(), RowTransactions.Count, RowTotal ?? RowTransactions.Sum(t => t.ConvertedAmount))));

    /// <summary>The cards that the agent says "Drain vs Gain" shows.</summary>
    public IReadOnlyList<BalanceFacet> Balances { get; set; } = [];

    /// <summary>The filter of every call of "Drain vs Gain".</summary>
    public List<ReportFilter> BalanceFilters { get; } = [];

    /// <summary>The filter of every call for the days of "Drain vs Gain".</summary>
    public List<ReportFilter> BalanceDaysFilters { get; } = [];

    /// <summary>The days that the agent says the first and the last transaction of "Drain vs Gain" fall on.</summary>
    public DaySpan? BalanceDays { get; set; }

    public bool FailBalances { get; set; }

    public Task<Result<IReadOnlyList<BalanceFacet>>> FetchDrainVsGainAsync(ReportFilter filter)
    {
        BalanceFilters.Add(filter);
        return Task.FromResult(FailBalances
            ? Result<IReadOnlyList<BalanceFacet>>.Failure(new InvalidOperationException("no"))
            : Result<IReadOnlyList<BalanceFacet>>.Success(Balances));
    }

    public Task<Result<DaySpan?>> FetchDrainVsGainDaysAsync(ReportFilter filter)
    {
        BalanceDaysFilters.Add(filter);
        return Task.FromResult(FailDays
            ? Result<DaySpan?>.Failure(new InvalidOperationException("no"))
            : Result<DaySpan?>.Success(BalanceDays));
    }

    public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCategoryAsync(ReportFilter filter, bool groupSubcategories)
    {
        Filters.Add(filter);
        GainCalls.Add(groupSubcategories);
        return Next();
    }

    public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCounterpartyAsync(ReportFilter filter)
    {
        Filters.Add(filter);
        CounterpartyCalls++;
        return Next();
    }

    public int GainCounterpartyCalls { get; private set; }

    public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCounterpartyAsync(ReportFilter filter)
    {
        Filters.Add(filter);
        GainCounterpartyCalls++;
        return Next();
    }

    public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCategoryAsync(ReportFilter filter, bool groupSubcategories)
    {
        Filters.Add(filter);
        Calls.Add(groupSubcategories);
        return Next();
    }

    private Task<Result<IReadOnlyList<CurrencyFacet>>> Next()
    {
        if (Manual)
        {
            var source = new TaskCompletionSource<Result<IReadOnlyList<CurrencyFacet>>>();
            Pending.Add(source);
            return source.Task;
        }
        return Task.FromResult(Fail
            ? Result<IReadOnlyList<CurrencyFacet>>.Failure(new InvalidOperationException("no"))
            : Result<IReadOnlyList<CurrencyFacet>>.Success(Spending));
    }

    public static Result<IReadOnlyList<CurrencyFacet>> Answer(params CurrencyFacet[] spending) =>
        Result<IReadOnlyList<CurrencyFacet>>.Success(spending);
}

public class ReportsViewModelTests
{
    internal static CurrencyFacet Eur() => new()
    {
        CurrencyCode = "EUR",
        Total        = 1500m,
        Rows         =
        [
            new FacetRow { Id = Guid.CreateVersion7(), Name = "Cars → Fuel", Amount = 1000m, Share = 2m / 3m },
            new FacetRow { Id = null, Name = FacetRow.NoCategoryName, Amount = 500m, Share = 1m / 3m },
        ],
    };

    internal static CurrencyFacet Chf() => new()
    {
        CurrencyCode = "CHF",
        Total        = 40m,
        Rows         = [new FacetRow { Id = Guid.CreateVersion7(), Name = "Food", Amount = 40m, Share = 1m }],
    };

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    private static string Percent(decimal percent) => percent.ToString("0.0", CultureInfo.CurrentCulture) + "%";

    [Fact]
    public async Task Load_ListsTheCurrenciesInTheOrderOfTheAgent_EachWithItsTotalAndRows()
    {
        var agent = new FakeReportAgent { Spending = [Eur(), Chf()] };
        var vm    = new DrainByCategoryViewModel(agent);

        await vm.LoadAsync();

        Assert.Equal(["EUR", "CHF"], vm.Currencies.Select(c => c.CurrencyCode).ToArray());
        Assert.Equal(Money(1500m), vm.Currencies[0].TotalDisplay);
        Assert.Equal(Money(40m),   vm.Currencies[1].TotalDisplay);
        Assert.Equal(["Cars → Fuel", "No category"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());
        Assert.Equal([Money(1000m), Money(500m)],   vm.Currencies[0].Rows.Select(r => r.AmountDisplay).ToArray());
    }

    [Fact]
    public async Task EachRowShowsItsShareAsAPercentageWithOneDecimal_AndAsAFractionForTheBar()
    {
        var vm = new DrainByCategoryViewModel(new FakeReportAgent { Spending = [Eur(), Chf()] });

        await vm.LoadAsync();

        var rows = vm.Currencies[0].Rows;
        Assert.Equal([Percent(66.7m), Percent(33.3m)], rows.Select(r => r.PercentDisplay).ToArray());
        Assert.Equal(2d / 3d, rows[0].Share, 10);
        Assert.Equal(1d / 3d, rows[1].Share, 10);
        Assert.Equal(Percent(100m), vm.Currencies[1].Rows[0].PercentDisplay);
        Assert.Equal(1d, vm.Currencies[1].Rows[0].Share);
    }

    [Fact]
    public async Task ASmallShareIsShownAsItIs_NotRoundedUpToAWholePercent()
    {
        var spending = new CurrencyFacet
        {
            CurrencyCode = "EUR", Total = 1000m,
            Rows = [new FacetRow { Name = "Big", Amount = 996m, Share = 0.996m }, new FacetRow { Name = "Tiny", Amount = 4m, Share = 0.004m }],
        };
        var vm = new DrainByCategoryViewModel(new FakeReportAgent { Spending = [spending] });

        await vm.LoadAsync();

        Assert.Equal([Percent(99.6m), Percent(0.4m)], vm.Currencies[0].Rows.Select(r => r.PercentDisplay).ToArray());
    }

    [Fact]
    public async Task NothingIsSaidAboutAnEmptyReport_UntilItIsLoaded()
    {
        var vm = new DrainByCategoryViewModel(new FakeReportAgent());

        Assert.False(vm.IsEmpty);

        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.Empty(vm.Currencies);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task TheViewIsToldWhenTheReportStopsBeingEmpty()
    {
        var agent = new FakeReportAgent();
        var vm    = new DrainByCategoryViewModel(agent);
        await vm.LoadAsync();
        Assert.True(vm.IsEmpty);
        var changed = new List<string?>();
        vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        agent.Spending = [Eur()];
        await vm.LoadAsync();

        Assert.False(vm.IsEmpty);
        Assert.Contains(nameof(ReportViewModelBase.IsEmpty), changed);
    }

    [Fact]
    public async Task AReportWithSpendingIsNotEmpty()
    {
        var vm = new DrainByCategoryViewModel(new FakeReportAgent { Spending = [Eur()] });

        await vm.LoadAsync();

        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task AFailureShowsAMessage_AndNoWrongFigures()
    {
        var agent = new FakeReportAgent { Spending = [Eur()] };
        var vm    = new DrainByCategoryViewModel(agent);
        await vm.LoadAsync();

        agent.Fail = true;
        await vm.LoadAsync();

        Assert.Equal("Failed to load the report. Please try again.", vm.Error);
        Assert.Empty(vm.Currencies);
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task ALaterGoodLoad_ClearsTheMessage()
    {
        var agent = new FakeReportAgent { Fail = true };
        var vm    = new DrainByCategoryViewModel(agent);
        await vm.LoadAsync();

        agent.Fail = false;
        agent.Spending = [Eur()];
        await vm.LoadAsync();

        Assert.Null(vm.Error);
        Assert.Single(vm.Currencies);
    }

    [Fact]
    public async Task LoadingAgainReplacesTheLists_NoDuplicates()
    {
        var agent = new FakeReportAgent { Spending = [Eur(), Chf()] };
        var vm    = new DrainByCategoryViewModel(agent);
        await vm.LoadAsync();

        await vm.LoadAsync();

        Assert.Equal(2, vm.Currencies.Count);
        Assert.Equal(2, vm.Currencies[0].Rows.Count);
    }

    [Fact]
    public void AnEmptyReportOfSpending_SaysThereAreNoExpensesInThisPeriod() =>
        Assert.Equal("No expenses in this period.", new DrainByCategoryViewModel(new FakeReportAgent()).EmptyText);

    [Fact]
    public void TheReportsByCategory_ShareTheBehaviourOfTheCheckbox() =>
        Assert.IsAssignableFrom<CategoryReportViewModelBase>(new DrainByCategoryViewModel(new FakeReportAgent()));

    // ── Group subcategories ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task SubcategoriesAreNotGroupedByDefault()
    {
        var agent = new FakeReportAgent();
        var vm    = new DrainByCategoryViewModel(agent);

        await vm.LoadAsync();

        Assert.False(vm.GroupSubcategories);
        Assert.Equal([false], agent.Calls);
    }

    [Fact]
    public async Task TheCheckboxMakesTheReportAskForTheGroupedOrThePlainRows()
    {
        var agent = new FakeReportAgent { Spending = [Eur()] };
        var vm    = new DrainByCategoryViewModel(agent);
        await vm.LoadAsync();

        vm.GroupSubcategories = true;
        await vm.ReloadTask;
        vm.GroupSubcategories = false;
        await vm.ReloadTask;

        Assert.Equal([false, true, false], agent.Calls);
    }

    [Fact]
    public async Task TheRowsFollowTheCheckbox()
    {
        var plain   = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Cars → Fuel", Amount = 10m, Share = 1m }] };
        var grouped = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Cars", Amount = 10m, Share = 1m }] };
        var agent   = new GroupingFakeAgent(plain, grouped);
        var vm      = new DrainByCategoryViewModel(agent);
        await vm.LoadAsync();
        Assert.Equal(["Cars → Fuel"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());

        vm.GroupSubcategories = true;
        await vm.ReloadTask;

        Assert.Equal(["Cars"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());
    }

    [Fact]
    public async Task TheReloadTask_IsDoneOnlyWhenTheReloadIsDone()
    {
        var agent = new FakeReportAgent { Manual = true };
        var vm    = new DrainByCategoryViewModel(agent);

        vm.GroupSubcategories = true;

        Assert.False(vm.ReloadTask.IsCompleted);
        agent.Pending[0].SetResult(FakeReportAgent.Answer(Eur()));
        await vm.ReloadTask;
        Assert.Single(vm.Currencies);
    }

    private sealed class GroupingFakeAgent(CurrencyFacet plain, CurrencyFacet grouped) : IReportAgent
    {
        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCategoryAsync(ReportFilter filter, bool groupSubcategories) =>
            Task.FromResult(FakeReportAgent.Answer(groupSubcategories ? grouped : plain));

        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCategoryAsync(ReportFilter filter, bool groupSubcategories) => throw new NotSupportedException();
        public Task<Result<IReadOnlyList<BalanceFacet>>> FetchDrainVsGainAsync(ReportFilter filter) => throw new NotSupportedException();
        public Task<Result<DaySpan?>> FetchDrainVsGainDaysAsync(ReportFilter filter) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCounterpartyAsync(ReportFilter filter) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCounterpartyAsync(ReportFilter filter) => throw new NotSupportedException();


        public Task<Result<DaySpan?>> FetchTransactionDaysAsync(TransactionType type, ReportFilter filter) => throw new NotSupportedException();

        public Task<Result<ReportRowTransactions>> FetchCategoryRowTransactionsAsync(ReportFilter filter, TransactionType type, string currencyCode, Guid? categoryId, bool groupSubcategories, int skip, int take) => throw new NotSupportedException();

        public Task<Result<ReportRowTransactions>> FetchCounterpartyRowTransactionsAsync(ReportFilter filter, TransactionType type, string currencyCode, Guid? counterpartyId, int skip, int take) => throw new NotSupportedException();
    }

    [Fact]
    public async Task AnAnswerThatArrivesLate_DoesNotReplaceTheNewerOne()
    {
        var agent = new FakeReportAgent { Manual = true };
        var vm    = new DrainByCategoryViewModel(agent);
        var first = vm.LoadAsync();                  // asks for the plain rows
        vm.GroupSubcategories = true;                // asks for the grouped ones
        var grouped = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Grouped", Amount = 10m, Share = 1m }] };
        var plain   = new CurrencyFacet { CurrencyCode = "EUR", Total = 10m, Rows = [new FacetRow { Name = "Plain", Amount = 10m, Share = 1m }] };

        agent.Pending[1].SetResult(FakeReportAgent.Answer(grouped));
        await vm.ReloadTask;
        agent.Pending[0].SetResult(FakeReportAgent.Answer(plain));
        await first;

        Assert.Equal(["Grouped"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());
    }
}
