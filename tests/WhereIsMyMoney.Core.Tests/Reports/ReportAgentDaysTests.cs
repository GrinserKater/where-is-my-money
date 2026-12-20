using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The days of the first and the last transaction of a type (#86), in the local time zone: what the reports say about "All time".</summary>
public class ReportAgentDaysTests : IDisposable
{
    private static readonly TimeSpan Plus1 = TimeSpan.FromHours(1);

    private static readonly TimeZoneInfo ZonePlus1 = TimeZoneInfo.CreateCustomTimeZone("plus1", Plus1, "plus1", "plus1");

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;
    private readonly Guid             _eur = Guid.CreateVersion7();

    public ReportAgentDaysTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = _eur, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Add(string type, DateTimeOffset at)
    {
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = _eur,
            Type                 = type,
            Amount               = 1m,
            ConvertedAmount      = 1m,
            CurrencyCode         = "EUR",
            AccountCurrencyCode  = "EUR",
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

    private ReportAgent Agent(TimeZoneInfo? zone = null) => new(
        new TransactionRepository(_context), new CategoryRepository(_context), new CounterpartyRepository(_context),
        new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, Plus1), zone ?? ZonePlus1));

    private async Task<DaySpan?> Days(TransactionType type, TimeZoneInfo? zone = null)
    {
        var result = await Agent(zone).FetchTransactionDaysAsync(type, ReportFilter.AllTime);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    [Fact]
    public async Task ThereAreNoDays_WithoutTransactionsOfTheType()
    {
        Add("Income", new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));

        Assert.Null(await Days(TransactionType.Expense));
    }

    [Fact]
    public async Task TheDaysAreThoseOfTheFirstAndTheLastTransactionOfTheType()
    {
        Add("Expense", new DateTimeOffset(2015, 1, 25, 12, 0, 0, Plus1));
        Add("Expense", new DateTimeOffset(2029, 12, 31, 12, 0, 0, Plus1));
        Add("Expense", new DateTimeOffset(2020, 6, 6, 12, 0, 0, Plus1));
        Add("Income",  new DateTimeOffset(2001, 2, 3, 12, 0, 0, Plus1));
        Add("Income",  new DateTimeOffset(2040, 4, 5, 12, 0, 0, Plus1));

        var expenses = await Days(TransactionType.Expense);
        var income   = await Days(TransactionType.Income);

        Assert.Equal(new DaySpan(new DateOnly(2015, 1, 25), new DateOnly(2029, 12, 31)), expenses);
        Assert.Equal(new DaySpan(new DateOnly(2001, 2, 3), new DateOnly(2040, 4, 5)), income);
    }

    [Fact]
    public async Task OneTransactionIsTheFirstAndTheLastDay()
    {
        Add("Expense", new DateTimeOffset(2026, 5, 5, 12, 0, 0, Plus1));

        var span = await Days(TransactionType.Expense);

        Assert.Equal(new DateOnly(2026, 5, 5), span!.First);
        Assert.Equal(new DateOnly(2026, 5, 5), span.Last);
    }

    [Fact]
    public async Task TheDaysAreThoseOfTheLocalTimeZone_NotOfUtc()
    {
        // 23:30 on 31 December in UTC is 00:30 on 1 January at UTC+1; 00:30 on 1 July in UTC is 01:30 on 1 July
        Add("Expense", new DateTimeOffset(2026, 6, 30, 23, 30, 0, TimeSpan.Zero));   // 00:30 on 1 July locally
        Add("Expense", new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero));  // 00:30 on 1 January locally

        var span = await Days(TransactionType.Expense);

        Assert.Equal(new DateOnly(2026, 7, 1), span!.First);
        Assert.Equal(new DateOnly(2027, 1, 1), span.Last);
    }

    [Fact]
    public async Task ReturnsAFailure_WhenTheDatabaseFails()
    {
        _connection.Dispose();

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, ReportFilter.AllTime);

        Assert.False(result.IsSuccess);
    }
}
