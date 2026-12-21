using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// The filter by accounts of the reports (#88): a transaction counts when its account is among the chosen ones, whether the account is
/// hidden or archived or not, and it works for every sum of the reports and together with the period and the categories.
/// </summary>
public class TransactionRepositoryAccountFilterTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _main     = Guid.CreateVersion7();   // EUR
    private readonly Guid _savings  = Guid.CreateVersion7();   // CHF, hidden
    private readonly Guid _old      = Guid.CreateVersion7();   // EUR, archived
    private readonly Guid _food     = Guid.CreateVersion7();
    private readonly Guid _cars     = Guid.CreateVersion7();
    private readonly Guid _lidl     = Guid.CreateVersion7();

    private static readonly DateTimeOffset Jan = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Feb = new(2026, 2, 15, 12, 0, 0, TimeSpan.Zero);

    public TransactionRepositoryAccountFilterTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro", Symbol = "€" },
            new CurrencyEntity     { Code = "CHF", Name = "Franc", Symbol = "CHF" },
            new AccountEntity      { Id = _main,    Name = "Main",    CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _savings, Name = "Savings", CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 1, IsHidden = true },
            new AccountEntity      { Id = _old,     Name = "Old",     CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 2, IsArchived = true },
            new CategoryEntity     { Id = _food, Name = "Food" },
            new CategoryEntity     { Id = _cars, Name = "Cars" },
            new CounterpartyEntity { Id = _lidl, Name = "Lidl", Kind = "Payee" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private string CurrencyOf(Guid account) => account == _savings ? "CHF" : "EUR";

    private void Add(decimal amount, Guid account, string type = "Expense", Guid? category = null, DateTimeOffset? at = null)
    {
        var date = at ?? Jan;
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = account,
            Type                 = type,
            Amount               = amount,
            ConvertedAmount      = amount,
            CurrencyCode         = CurrencyOf(account),
            AccountCurrencyCode  = CurrencyOf(account),
            ExchangeRate         = 1m,
            CategoryId           = category,
            CounterpartyId       = _lidl,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = type != "Income",
            CreatedAt            = date,
            UpdatedAt            = date,
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private async Task<IReadOnlyList<CategorySum>> ByCategory(
        IReadOnlyCollection<Guid>? accounts, string type = "Expense", long? from = null, long? to = null, TransactionCategoryFilter? categories = null)
    {
        var result = await _repository.FetchSumsByCategoryAsync(type, from, to, categories, accounts);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<decimal> ByCounterparty(IReadOnlyCollection<Guid>? accounts, string type = "Expense")
    {
        var result = await _repository.FetchSumsByCounterpartyAsync(type, null, null, null, accounts);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Sum(s => s.Total);
    }

    private async Task<TransactionDateRange?> Range(IReadOnlyCollection<Guid>? accounts, string type = "Expense")
    {
        var result = await _repository.FetchDateRangeAsync(type, null, accounts);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private void AddThree()
    {
        Add(1m,   _main);
        Add(10m,  _savings);
        Add(100m, _old);
    }

    // ── by category ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WithNoFilter_EveryAccountCounts()
    {
        AddThree();

        Assert.Equal(111m, (await ByCategory(null)).Sum(s => s.Total));
    }

    [Fact]
    public async Task WithNoAccountChosen_EveryAccountCounts()
    {
        AddThree();

        Assert.Equal(111m, (await ByCategory([])).Sum(s => s.Total));
    }

    [Fact]
    public async Task OnlyTheChosenAccountCounts()
    {
        AddThree();

        Assert.Equal(1m,   (await ByCategory([_main])).Sum(s => s.Total));
        Assert.Equal(10m,  (await ByCategory([_savings])).Sum(s => s.Total));
        Assert.Equal(100m, (await ByCategory([_old])).Sum(s => s.Total));
    }

    [Fact]
    public async Task SeveralChosenAccountsCountTogether_HiddenAndArchivedOnesToo()
    {
        AddThree();

        Assert.Equal(11m,  (await ByCategory([_main, _savings])).Sum(s => s.Total));
        Assert.Equal(101m, (await ByCategory([_main, _old])).Sum(s => s.Total));
    }

    [Fact]
    public async Task AnAccountThatIsNotThere_CountsNothing()
    {
        AddThree();

        Assert.Empty(await ByCategory([Guid.CreateVersion7()]));
    }

    [Fact]
    public async Task TheSumsStayPerCurrencyOfTheAccount()
    {
        AddThree();

        var sums = await ByCategory([_main, _savings]);

        Assert.Equal(1m,  sums.Single(s => s.CurrencyCode == "EUR").Total);
        Assert.Equal(10m, sums.Single(s => s.CurrencyCode == "CHF").Total);

        var onlySavings = await ByCategory([_savings]);
        Assert.Equal("CHF", Assert.Single(onlySavings).CurrencyCode);
    }

    [Fact]
    public async Task OnlyTheTypeThatIsAskedForCounts_WhateverTheAccountIs()
    {
        Add(1m,  _main, "Expense");
        Add(10m, _main, "Income");
        Add(100m, _main, "Transfer");

        Assert.Equal(1m,  (await ByCategory([_main], "Expense")).Sum(s => s.Total));
        Assert.Equal(10m, (await ByCategory([_main], "Income")).Sum(s => s.Total));
    }

    // ── together with the other filters ─────────────────────────────────────────────────

    [Fact]
    public async Task TheFilterWorksTogetherWithThePeriod()
    {
        Add(1m,  _main, at: Jan);
        Add(10m, _main, at: Feb);
        Add(100m, _savings, at: Feb);

        var from = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

        Assert.Equal(10m, (await ByCategory([_main], from: from)).Sum(s => s.Total));
    }

    [Fact]
    public async Task TheFilterWorksTogetherWithTheCategories()
    {
        Add(1m,   _main,    category: _food);
        Add(10m,  _main,    category: _cars);
        Add(100m, _savings, category: _food);

        var food = new TransactionCategoryFilter([_food], false);

        Assert.Equal(1m, (await ByCategory([_main], categories: food)).Sum(s => s.Total));
        Assert.Equal(11m, (await ByCategory([_main], categories: new TransactionCategoryFilter([_food, _cars], false))).Sum(s => s.Total));
    }

    // ── by counterparty and the dates ───────────────────────────────────────────────────

    [Fact]
    public async Task ByCounterparty_OnlyTheChosenAccountsCount()
    {
        AddThree();

        Assert.Equal(111m, await ByCounterparty(null));
        Assert.Equal(111m, await ByCounterparty([]));
        Assert.Equal(11m,  await ByCounterparty([_main, _savings]));
        Assert.Equal(100m, await ByCounterparty([_old]));
        Assert.Equal(0m,   await ByCounterparty([Guid.CreateVersion7()]));
    }

    [Fact]
    public async Task TheDates_AreThoseOfTheChosenAccounts()
    {
        Add(1m, _main,    at: Jan);
        Add(1m, _savings, at: Feb);
        Add(1m, _old,     at: new DateTimeOffset(2030, 5, 5, 12, 0, 0, TimeSpan.Zero));

        var all   = await Range(null);
        var both  = await Range([_main, _savings]);
        var one   = await Range([_savings]);
        var none  = await Range([Guid.CreateVersion7()]);

        Assert.Equal(Jan.UtcTicks, all!.FirstTicks);
        Assert.Equal(new DateTimeOffset(2030, 5, 5, 12, 0, 0, TimeSpan.Zero).UtcTicks, all.LastTicks);
        Assert.Equal(Jan.UtcTicks, both!.FirstTicks);
        Assert.Equal(Feb.UtcTicks, both.LastTicks);
        Assert.Equal(Feb.UtcTicks, one!.FirstTicks);
        Assert.Equal(Feb.UtcTicks, one.LastTicks);
        Assert.Null(none);
    }
}
