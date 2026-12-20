using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// The sums of the transactions of one type per counterparty and per currency of the account (the reports by counterparty, #85 and #94):
/// only that type counts, in the currency of the account, whatever the counterparty or the account is, and every sum is made in the database.
/// </summary>
public class TransactionRepositorySumsByCounterpartyTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _eur1  = Guid.CreateVersion7();
    private readonly Guid _eur2  = Guid.CreateVersion7();
    private readonly Guid _chf   = Guid.CreateVersion7();
    private readonly Guid _lidl  = Guid.CreateVersion7();
    private readonly Guid _shell = Guid.CreateVersion7();
    private readonly Guid _acme  = Guid.CreateVersion7();

    public TransactionRepositorySumsByCounterpartyTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context    = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro",  Symbol = "€" },
            new CurrencyEntity     { Code = "CHF", Name = "Franc", Symbol = "Fr" },
            new AccountEntity      { Id = _eur1, Name = "Main",   CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _eur2, Name = "Hidden", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1, IsHidden = true },
            new AccountEntity      { Id = _chf,  Name = "Swiss",  CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 2, IsArchived = true },
            new CounterpartyEntity { Id = _lidl,  Name = "Lidl",  Kind = "Payee" },
            new CounterpartyEntity { Id = _shell, Name = "Shell", Kind = "Payee", IsArchived = true },
            new CounterpartyEntity { Id = _acme,  Name = "Acme",  Kind = "Payer" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private async Task Add(Guid accountId, string type, decimal converted, Guid? counterpartyId = null, string accountCurrency = "EUR",
        decimal? amount = null, string currency = "EUR", DateTimeOffset? at = null)
    {
        var date = at ?? DateTimeOffset.UtcNow;
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = accountId,
            Type                 = type,
            Amount               = amount ?? converted,
            ConvertedAmount      = converted,
            CurrencyCode         = currency,
            AccountCurrencyCode  = accountCurrency,
            ExchangeRate         = 1m,
            CounterpartyId       = counterpartyId,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = type != "Income",
            CreatedAt            = date,
            UpdatedAt            = date,
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private async Task<IReadOnlyList<CounterpartySum>> Fetch(string type = "Expense", long? fromTicks = null, long? toTicks = null)
    {
        var result = await _repository.FetchSumsByCounterpartyAsync(type, fromTicks, toTicks);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    [Fact]
    public async Task ReturnsNothing_WhenThereAreNoTransactions()
    {
        Assert.Empty(await Fetch());
    }

    [Fact]
    public async Task OnlyExpensesCount_NotIncomeTransfersOrBalanceAdjustments()
    {
        await Add(_eur1, "Expense",           10m, _lidl);
        await Add(_eur1, "Income",           500m, _lidl);
        await Add(_eur1, "Transfer",         200m, _lidl);
        await Add(_eur2, "Transfer",         200m, _lidl);
        await Add(_eur1, "BalanceAdjustment", 77m, _lidl);

        var only = Assert.Single(await Fetch());

        Assert.Equal(10m, only.Total);
    }

    [Fact]
    public async Task TheAmountInTheCurrencyOfTheAccountCounts_NotTheAmountInTheCurrencyOfTheTransaction()
    {
        // 40 EUR paid from the Swiss account, which took 38 CHF for it
        await Add(_chf, "Expense", converted: 38m, _lidl, accountCurrency: "CHF", amount: 40m, currency: "EUR");

        var only = Assert.Single(await Fetch());

        Assert.Equal("CHF", only.CurrencyCode);
        Assert.Equal(38m, only.Total);
    }

    [Fact]
    public async Task EachCounterpartyAndEachCurrencyOfTheAccountHasItsOwnSum()
    {
        await Add(_eur1, "Expense", 10m, _lidl);
        await Add(_eur1, "Expense", 20m, _shell);
        await Add(_chf,  "Expense", 5m,  _lidl, accountCurrency: "CHF");

        var sums = await Fetch();

        Assert.Equal(3, sums.Count);
        Assert.Equal(10m, sums.Single(s => s.CounterpartyId == _lidl  && s.CurrencyCode == "EUR").Total);
        Assert.Equal(20m, sums.Single(s => s.CounterpartyId == _shell && s.CurrencyCode == "EUR").Total);
        Assert.Equal(5m,  sums.Single(s => s.CounterpartyId == _lidl  && s.CurrencyCode == "CHF").Total);
    }

    [Fact]
    public async Task ExpensesOfSeveralAccountsInOneCurrencyAreAddedUp_HiddenAndArchivedAccountsToo()
    {
        await Add(_eur1, "Expense", 10m, _lidl);
        await Add(_eur2, "Expense", 15m, _lidl);                              // a hidden account
        await Add(_chf,  "Expense", 4m,  _lidl, accountCurrency: "CHF");      // an archived account
        await Add(_chf,  "Expense", 6m,  _lidl, accountCurrency: "CHF");

        var sums = await Fetch();

        Assert.Equal(25m, sums.Single(s => s.CurrencyCode == "EUR").Total);
        Assert.Equal(10m, sums.Single(s => s.CurrencyCode == "CHF").Total);
    }

    [Fact]
    public async Task ExpensesWithoutACounterpartyAreOneRowWithNoCounterpartyId()
    {
        await Add(_eur1, "Expense", 3m);
        await Add(_eur2, "Expense", 4m);
        await Add(_eur1, "Expense", 100m, _lidl);

        var sums = await Fetch();

        var none = Assert.Single(sums, s => s.CounterpartyId is null);
        Assert.Equal(7m, none.Total);
    }

    [Fact]
    public async Task AnArchivedCounterpartyCounts_AndSoDoesAnExpenseOfAPayer()
    {
        await Add(_eur1, "Expense", 8m, _shell);   // archived
        await Add(_eur1, "Expense", 9m, _acme);    // a payer, which the application never gives to an expense but the database allows

        var sums = await Fetch();

        Assert.Equal(8m, sums.Single(s => s.CounterpartyId == _shell).Total);
        Assert.Equal(9m, sums.Single(s => s.CounterpartyId == _acme).Total);
    }

    [Fact]
    public async Task TheSumIsExact_NotAFloatingPointApproximation()
    {
        await Add(_eur1, "Expense", 0.1m, _lidl);
        await Add(_eur1, "Expense", 0.2m, _lidl);
        await Add(_eur1, "Expense", 0.7m, _lidl);

        var only = Assert.Single(await Fetch());

        Assert.Equal(1.0m, only.Total);
    }

    [Fact]
    public async Task ReturnsAFailure_WhenTheDatabaseFails()
    {
        _connection.Dispose();

        var result = await _repository.FetchSumsByCounterpartyAsync("Expense");

        Assert.False(result.IsSuccess);
    }

    // ── Income (#94) ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ForIncome_OnlyIncomeCounts_NotExpensesTransfersOrBalanceAdjustments()
    {
        await Add(_eur1, "Income",            10m, _acme);
        await Add(_eur1, "Expense",          500m, _acme);
        await Add(_eur1, "Transfer",         200m, _acme);
        await Add(_eur2, "Transfer",         200m, _acme);
        await Add(_eur1, "BalanceAdjustment", 77m, _acme);

        var only = Assert.Single(await Fetch("Income"));

        Assert.Equal(10m, only.Total);
    }

    [Fact]
    public async Task ForIncome_TheAmountInTheCurrencyOfTheAccountCounts_NotTheAmountInTheCurrencyOfTheTransaction()
    {
        // 40 EUR received on the Swiss account, which got 38 CHF for it
        await Add(_chf, "Income", converted: 38m, _acme, accountCurrency: "CHF", amount: 40m, currency: "EUR");

        var only = Assert.Single(await Fetch("Income"));

        Assert.Equal("CHF", only.CurrencyCode);
        Assert.Equal(38m, only.Total);
    }

    [Fact]
    public async Task ForIncome_EachCounterpartyAndEachCurrencyOfTheAccountHasItsOwnSum()
    {
        await Add(_eur1, "Income", 10m, _acme);
        await Add(_eur1, "Income", 20m, _lidl);
        await Add(_chf,  "Income", 5m,  _acme, accountCurrency: "CHF");

        var sums = await Fetch("Income");

        Assert.Equal(3, sums.Count);
        Assert.Equal(10m, sums.Single(s => s.CounterpartyId == _acme && s.CurrencyCode == "EUR").Total);
        Assert.Equal(20m, sums.Single(s => s.CounterpartyId == _lidl && s.CurrencyCode == "EUR").Total);
        Assert.Equal(5m,  sums.Single(s => s.CounterpartyId == _acme && s.CurrencyCode == "CHF").Total);
    }

    [Fact]
    public async Task ForIncome_SeveralAccountsInOneCurrencyAreAddedUp_HiddenAndArchivedAccountsToo()
    {
        await Add(_eur1, "Income", 10m, _acme);
        await Add(_eur2, "Income", 15m, _acme);                              // a hidden account
        await Add(_chf,  "Income", 4m,  _acme, accountCurrency: "CHF");      // an archived account
        await Add(_chf,  "Income", 6m,  _acme, accountCurrency: "CHF");

        var sums = await Fetch("Income");

        Assert.Equal(25m, sums.Single(s => s.CurrencyCode == "EUR").Total);
        Assert.Equal(10m, sums.Single(s => s.CurrencyCode == "CHF").Total);
    }

    [Fact]
    public async Task ForIncome_IncomeWithoutACounterpartyIsOneRowWithNoCounterpartyId()
    {
        await Add(_eur1, "Income", 3m);
        await Add(_eur2, "Income", 4m);
        await Add(_eur1, "Income", 100m, _acme);

        var none = Assert.Single(await Fetch("Income"), s => s.CounterpartyId is null);

        Assert.Equal(7m, none.Total);
    }

    [Fact]
    public async Task ForIncome_AnArchivedCounterpartyCounts()
    {
        await Add(_eur1, "Income", 8m, _shell);   // archived

        var only = Assert.Single(await Fetch("Income"));

        Assert.Equal(_shell, only.CounterpartyId);
        Assert.Equal(8m, only.Total);
    }

    [Fact]
    public async Task EachTypeHasItsOwnSums_TheExpensesAndTheIncomeOfOneCounterpartyAreNotMixed()
    {
        await Add(_eur1, "Expense", 10m, _lidl);
        await Add(_eur1, "Income",  70m, _lidl);

        Assert.Equal(10m, Assert.Single(await Fetch("Expense")).Total);
        Assert.Equal(70m, Assert.Single(await Fetch("Income")).Total);
    }

    [Fact]
    public async Task ForIncome_ReturnsNothing_WhenThereIsOnlySpending()
    {
        await Add(_eur1, "Expense", 10m, _lidl);

        Assert.Empty(await Fetch("Income"));
    }

    // ── the period (#86) ─────────────────────────────────────────────────────────────────

    private static readonly DateTimeOffset From = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To   = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ThePeriodStartsAtItsFirstTick_AndTheTickBeforeItIsOutside()
    {
        await Add(_eur1, "Expense", 1m,  at: From.AddTicks(-1));
        await Add(_eur1, "Expense", 10m, at: From);

        var only = Assert.Single(await Fetch(fromTicks: From.UtcTicks));

        Assert.Equal(10m, only.Total);
    }

    [Fact]
    public async Task ThePeriodEndsBeforeItsEndTick_AndTheTickItselfIsOutside()
    {
        await Add(_eur1, "Expense", 10m, at: To.AddTicks(-1));
        await Add(_eur1, "Expense", 1m,  at: To);

        var only = Assert.Single(await Fetch(toTicks: To.UtcTicks));

        Assert.Equal(10m, only.Total);
    }

    [Fact]
    public async Task OnlyTheTransactionsInsideThePeriodAreAddedUp()
    {
        await Add(_eur1, "Expense", 1m,   at: From.AddDays(-1));
        await Add(_eur1, "Expense", 10m,  at: From.AddDays(5));
        await Add(_eur2, "Expense", 20m,  at: From.AddDays(20));
        await Add(_eur1, "Expense", 100m, at: To.AddDays(1));

        var only = Assert.Single(await Fetch(fromTicks: From.UtcTicks, toTicks: To.UtcTicks));

        Assert.Equal(30m, only.Total);
    }

    [Fact]
    public async Task WithoutAnEndTheFutureCounts_AndWithoutAStartThePastCounts()
    {
        await Add(_eur1, "Expense", 1m,   at: From.AddYears(-30));
        await Add(_eur1, "Expense", 10m,  at: From.AddDays(3));
        await Add(_eur1, "Expense", 100m, at: To.AddYears(30));

        Assert.Equal(110m, Assert.Single(await Fetch(fromTicks: From.UtcTicks)).Total);
        Assert.Equal(11m,  Assert.Single(await Fetch(toTicks: To.UtcTicks)).Total);
        Assert.Equal(111m, Assert.Single(await Fetch()).Total);
    }

    [Fact]
    public async Task ThePeriodAppliesToTheTypeAndToEachCurrencyToo()
    {
        await Add(_eur1, "Expense", 10m, at: From.AddDays(1));
        await Add(_eur1, "Income",  50m, at: From.AddDays(1));
        await Add(_chf,  "Expense", 7m,  accountCurrency: "CHF", at: From.AddDays(2));
        await Add(_chf,  "Expense", 9m,  accountCurrency: "CHF", at: From.AddDays(-2));

        var sums = await Fetch(fromTicks: From.UtcTicks, toTicks: To.UtcTicks);

        Assert.Equal(2, sums.Count);
        Assert.Equal(10m, sums.Single(s => s.CurrencyCode == "EUR").Total);
        Assert.Equal(7m,  sums.Single(s => s.CurrencyCode == "CHF").Total);
    }

    [Fact]
    public async Task ThePeriodIsComparedInUtc_WhateverTheOffsetOfTheTransactionIs()
    {
        // 01:30 at +02:00 on 1 December is 23:30 of 30 November in UTC: before the period
        await Add(_eur1, "Expense", 10m, at: new DateTimeOffset(2026, 12, 1, 1, 30, 0, TimeSpan.FromHours(2)));
        // 23:30 at -02:00 on 31 December is 01:30 of 1 January in UTC: after the period
        await Add(_eur1, "Expense", 20m, at: new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.FromHours(-2)));
        // 00:30 at +02:00 on 1 January is 22:30 of 31 December in UTC: in the period
        await Add(_eur1, "Expense", 30m, at: new DateTimeOffset(2027, 1, 1, 0, 30, 0, TimeSpan.FromHours(2)));
        // 22:00 at -02:00 on 30 November is exactly 00:00 of 1 December in UTC: in the period
        await Add(_eur1, "Expense", 40m, at: new DateTimeOffset(2026, 11, 30, 22, 0, 0, TimeSpan.FromHours(-2)));

        var only = Assert.Single(await Fetch(fromTicks: From.UtcTicks, toTicks: To.UtcTicks));

        Assert.Equal(70m, only.Total);
    }
}
