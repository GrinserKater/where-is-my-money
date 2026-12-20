using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>The dates of the first and the last transaction of one type (#86): what the reports say about "All time".</summary>
public class TransactionRepositoryDateRangeTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _eur1 = Guid.CreateVersion7();
    private readonly Guid _eur2 = Guid.CreateVersion7();
    private readonly Guid _chf  = Guid.CreateVersion7();

    public TransactionRepositoryDateRangeTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro",  Symbol = "€" },
            new CurrencyEntity { Code = "CHF", Name = "Franc", Symbol = "Fr" },
            new AccountEntity  { Id = _eur1, Name = "Main",   CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity  { Id = _eur2, Name = "Hidden", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1, IsHidden = true },
            new AccountEntity  { Id = _chf,  Name = "Swiss",  CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 2, IsArchived = true });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Add(Guid accountId, string type, DateTimeOffset at, string currency = "EUR")
    {
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = accountId,
            Type                 = type,
            Amount               = 1m,
            ConvertedAmount      = 1m,
            CurrencyCode         = currency,
            AccountCurrencyCode  = currency,
            ExchangeRate         = 1m,
            TransactionDate      = at,
            TransactionDateTicks = at.UtcTicks,
            IsDebit              = type != "Income",
            CreatedAt            = at,
            UpdatedAt            = at,
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private static DateTimeOffset At(int year, int month, int day, int hour = 12) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    private async Task<TransactionDateRange?> Fetch(string type = "Expense")
    {
        var result = await _repository.FetchDateRangeAsync(type);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    [Fact]
    public async Task ThereIsNoRange_WithoutTransactions()
    {
        Assert.Null(await Fetch());
    }

    [Fact]
    public async Task ThereIsNoRange_WhenThereAreOnlyTransactionsOfOtherTypes()
    {
        Add(_eur1, "Income",   At(2026, 1, 1));
        Add(_eur1, "Transfer", At(2026, 1, 2));
        Add(_eur1, "BalanceAdjustment", At(2026, 1, 3));

        Assert.Null(await Fetch("Expense"));
    }

    [Fact]
    public async Task OneTransactionIsTheFirstAndTheLast()
    {
        var at = At(2026, 5, 5, 8);
        Add(_eur1, "Expense", at);

        var range = await Fetch();

        Assert.Equal(new TransactionDateRange(at.UtcTicks, at.UtcTicks), range);
    }

    [Fact]
    public async Task TheRangeRunsFromTheEarliestToTheLatestTransaction_WhateverTheOrderTheyWereAddedIn()
    {
        Add(_eur1, "Expense", At(2026, 5, 5));
        Add(_eur1, "Expense", At(2015, 1, 25));   // the earliest, added after
        Add(_eur1, "Expense", At(2029, 12, 31));  // the latest, in the future
        Add(_eur1, "Expense", At(2020, 6, 6));

        var range = await Fetch();

        Assert.Equal(At(2015, 1, 25).UtcTicks, range!.FirstTicks);
        Assert.Equal(At(2029, 12, 31).UtcTicks, range.LastTicks);
    }

    [Fact]
    public async Task OnlyTheAskedTypeCounts()
    {
        Add(_eur1, "Expense", At(2020, 1, 1));
        Add(_eur1, "Expense", At(2021, 1, 1));
        Add(_eur1, "Income",  At(2010, 1, 1));    // earlier than any expense
        Add(_eur1, "Income",  At(2030, 1, 1));    // later than any expense
        Add(_eur1, "Transfer", At(2005, 1, 1));
        Add(_eur1, "BalanceAdjustment", At(2035, 1, 1));

        var expenses = await Fetch("Expense");
        var income   = await Fetch("Income");

        Assert.Equal((At(2020, 1, 1).UtcTicks, At(2021, 1, 1).UtcTicks), (expenses!.FirstTicks, expenses.LastTicks));
        Assert.Equal((At(2010, 1, 1).UtcTicks, At(2030, 1, 1).UtcTicks), (income!.FirstTicks, income.LastTicks));
    }

    [Fact]
    public async Task EveryAccountCounts_HiddenAndArchivedToo_InEveryCurrency()
    {
        Add(_eur1, "Expense", At(2022, 1, 1));
        Add(_eur2, "Expense", At(2021, 1, 1));                 // a hidden account
        Add(_chf,  "Expense", At(2023, 1, 1), currency: "CHF"); // an archived account

        var range = await Fetch();

        Assert.Equal((At(2021, 1, 1).UtcTicks, At(2023, 1, 1).UtcTicks), (range!.FirstTicks, range.LastTicks));
    }

    [Fact]
    public async Task TheRangeIsComparedInUtc_WhateverTheOffsetOfTheTransactionIs()
    {
        // 01:30 at +02:00 on 2 January is 23:30 of 1 January in UTC: the earlier moment
        var early = new DateTimeOffset(2026, 1, 2, 1, 30, 0, TimeSpan.FromHours(2));
        var late  = new DateTimeOffset(2026, 1, 1, 23, 45, 0, TimeSpan.Zero);
        Add(_eur1, "Expense", late);
        Add(_eur1, "Expense", early);

        var range = await Fetch();

        Assert.Equal(early.UtcTicks, range!.FirstTicks);
        Assert.Equal(late.UtcTicks,  range.LastTicks);
    }

    [Fact]
    public async Task ReturnsAFailure_WhenTheDatabaseFails()
    {
        _connection.Dispose();

        var result = await _repository.FetchDateRangeAsync("Expense");

        Assert.False(result.IsSuccess);
    }
}
