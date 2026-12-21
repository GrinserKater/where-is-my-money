using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The filter by accounts (#88) in every report: drain and gain, by category and by counterparty, and in the days of "All time".</summary>
public class ReportAgentAccountFilterTests : IDisposable
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    private readonly Guid _main    = Guid.CreateVersion7();   // EUR
    private readonly Guid _savings = Guid.CreateVersion7();   // EUR, hidden
    private readonly Guid _old     = Guid.CreateVersion7();   // EUR, archived
    private readonly Guid _food    = Guid.CreateVersion7();
    private readonly Guid _cars    = Guid.CreateVersion7();
    private readonly Guid _lidl    = Guid.CreateVersion7();

    public ReportAgentAccountFilterTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity      { Id = _main,    Name = "Main",    CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _savings, Name = "Savings", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1, IsHidden = true },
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

    private static DateTimeOffset At(int year, int month, int day) => new(year, month, day, 12, 0, 0, TimeSpan.Zero);

    /// <summary>An expense and an income of the same amount, so that every report has something to count.</summary>
    private void Add(decimal amount, Guid account, Guid? category = null, DateTimeOffset? at = null)
    {
        var date = at ?? At(2026, 12, 15);
        foreach (var type in new[] { "Expense", "Income" })
        {
            _context.Add(new TransactionEntity
            {
                Id                   = Guid.CreateVersion7(),
                AccountId            = account,
                Type                 = type,
                Amount               = amount,
                ConvertedAmount      = amount,
                CurrencyCode         = "EUR",
                AccountCurrencyCode  = "EUR",
                ExchangeRate         = 1m,
                CategoryId           = category,
                CounterpartyId       = _lidl,
                TransactionDate      = date,
                TransactionDateTicks = date.UtcTicks,
                IsDebit              = type != "Income",
                CreatedAt            = date,
                UpdatedAt            = date,
            });
        }
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private ReportAgent Agent() => new(
        new TransactionRepository(_context), new CategoryRepository(_context), new CounterpartyRepository(_context),
        new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), Zone));

    private static ReportFilter Filter(params Guid[] accounts) => new(ReportPeriod.AllTime, CategoryFilter.None, new AccountFilter(accounts));

    private static async Task<decimal> TotalOf(Task<Result<IReadOnlyList<CurrencyFacet>>> report)
    {
        var result = await report;
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.SingleOrDefault(c => c.CurrencyCode == "EUR")?.Total ?? 0m;
    }

    private static Task<Result<IReadOnlyList<CurrencyFacet>>> Report(IReportAgent agent, int which, ReportFilter filter) => which switch
    {
        0 => agent.FetchDrainByCategoryAsync(filter, false),
        1 => agent.FetchGainByCategoryAsync(filter, false),
        2 => agent.FetchDrainByCounterpartyAsync(filter),
        3 => agent.FetchGainByCounterpartyAsync(filter),
        _ => throw new ArgumentOutOfRangeException(nameof(which)),
    };

    [Theory]
    [InlineData(0)]   // drain by category
    [InlineData(1)]   // gain by category
    [InlineData(2)]   // drain by counterparty
    [InlineData(3)]   // gain by counterparty
    public async Task EveryReportCountsOnlyTheChosenAccounts(int which)
    {
        Add(1m,   _main);
        Add(10m,  _savings);
        Add(100m, _old);

        Assert.Equal(111m, await TotalOf(Report(Agent(), which, ReportFilter.AllTime)));
        Assert.Equal(111m, await TotalOf(Report(Agent(), which, Filter())));
        Assert.Equal(1m,   await TotalOf(Report(Agent(), which, Filter(_main))));
        Assert.Equal(10m,  await TotalOf(Report(Agent(), which, Filter(_savings))));   // hidden
        Assert.Equal(100m, await TotalOf(Report(Agent(), which, Filter(_old))));       // archived
        Assert.Equal(101m, await TotalOf(Report(Agent(), which, Filter(_main, _old))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task TheFilterWorksTogetherWithThePeriodAndTheCategories(int which)
    {
        Add(1m,   _main, _food, At(2026, 11, 20));
        Add(10m,  _main, _food, At(2026, 12, 20));
        Add(100m, _main, _cars, At(2026, 12, 21));
        Add(1000m, _savings, _food, At(2026, 12, 22));

        var filter = new ReportFilter(ReportPeriod.ThisMonth, new CategoryFilter([_food], false), new AccountFilter([_main]));

        Assert.Equal(10m, await TotalOf(Report(Agent(), which, filter)));
    }

    [Fact]
    public async Task TheDaysOfTheFirstAndTheLastTransactionAreThoseOfTheChosenAccounts()
    {
        Add(1m, _main,    at: At(2010, 1, 1));
        Add(1m, _savings, at: At(2020, 5, 5));
        Add(1m, _savings, at: At(2021, 6, 6));
        Add(1m, _old,     at: At(2035, 1, 1));

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter(_savings));

        Assert.Equal(new DaySpan(new DateOnly(2020, 5, 5), new DateOnly(2021, 6, 6)), result.Value);
    }

    [Fact]
    public async Task TheDaysAreThoseOfAllTheTransactions_WhenNoAccountIsChosen()
    {
        Add(1m, _main, at: At(2010, 1, 1));
        Add(1m, _old,  at: At(2035, 1, 1));

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, ReportFilter.AllTime);

        Assert.Equal(new DaySpan(new DateOnly(2010, 1, 1), new DateOnly(2035, 1, 1)), result.Value);
    }

    [Fact]
    public async Task ThereAreNoDays_WhenTheChosenAccountsHaveNoTransactions()
    {
        Add(1m, _main);

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter(_savings));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }
}
