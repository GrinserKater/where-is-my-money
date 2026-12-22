using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The filter by tags (#89) in every report: drain and gain, by category and by counterparty, and in the days of "All time".</summary>
public class ReportAgentTagFilterTests : IDisposable
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    private readonly Guid _main    = Guid.CreateVersion7();
    private readonly Guid _savings = Guid.CreateVersion7();
    private readonly Guid _food    = Guid.CreateVersion7();
    private readonly Guid _cars    = Guid.CreateVersion7();
    private readonly Guid _lidl    = Guid.CreateVersion7();
    private readonly Guid _holiday = Guid.CreateVersion7();
    private readonly Guid _work    = Guid.CreateVersion7();
    private readonly Guid _gift    = Guid.CreateVersion7();   // archived

    public ReportAgentTagFilterTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity      { Id = _main,    Name = "Main",    CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _savings, Name = "Savings", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1 },
            new CategoryEntity     { Id = _food, Name = "Food" },
            new CategoryEntity     { Id = _cars, Name = "Cars" },
            new CounterpartyEntity { Id = _lidl, Name = "Lidl", Kind = "Payee" },
            new TagEntity          { Id = _holiday, Name = "holiday" },
            new TagEntity          { Id = _work,    Name = "work" },
            new TagEntity          { Id = _gift,    Name = "gift", IsArchived = true });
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
    private void Add(decimal amount, Guid[] tags, Guid? account = null, Guid? category = null, DateTimeOffset? at = null)
    {
        var date = at ?? At(2026, 12, 15);
        foreach (var type in new[] { "Expense", "Income" })
        {
            _context.Add(new TransactionEntity
            {
                Id                   = Guid.CreateVersion7(),
                AccountId            = account ?? _main,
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
                TransactionTags      = tags.Select(t => new TransactionTagEntity { TagId = t }).ToList(),
            });
        }
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private ReportAgent Agent() => new(
        new TransactionRepository(_context), new CategoryRepository(_context), new CounterpartyRepository(_context),
        new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), Zone));

    private static ReportFilter Filter(TagMatch match, params Guid[] tags) =>
        new(ReportPeriod.AllTime, CategoryFilter.None, AccountFilter.None, new TagFilter(tags, match));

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

    private void AddFive()
    {
        Add(1m,     []);
        Add(10m,    [_holiday]);
        Add(100m,   [_work]);
        Add(1000m,  [_holiday, _work]);
        Add(10000m, [_holiday, _work, _gift]);
    }

    [Theory]
    [InlineData(0)]   // drain by category
    [InlineData(1)]   // gain by category
    [InlineData(2)]   // drain by counterparty
    [InlineData(3)]   // gain by counterparty
    public async Task EveryReportCountsOnlyTheMatchingTransactions(int which)
    {
        AddFive();

        Assert.Equal(11111m, await TotalOf(Report(Agent(), which, ReportFilter.AllTime)));
        Assert.Equal(11111m, await TotalOf(Report(Agent(), which, Filter(TagMatch.Any))));
        Assert.Equal(11111m, await TotalOf(Report(Agent(), which, Filter(TagMatch.All))));
        Assert.Equal(11010m, await TotalOf(Report(Agent(), which, Filter(TagMatch.Any, _holiday))));
        Assert.Equal(11110m, await TotalOf(Report(Agent(), which, Filter(TagMatch.Any, _holiday, _work))));   // each counts once
        Assert.Equal(11000m, await TotalOf(Report(Agent(), which, Filter(TagMatch.All, _holiday, _work))));
        Assert.Equal(10000m, await TotalOf(Report(Agent(), which, Filter(TagMatch.Any, _gift))));             // an archived tag
        Assert.Equal(0m,     await TotalOf(Report(Agent(), which, Filter(TagMatch.Any, Guid.CreateVersion7()))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task TheFilterWorksTogetherWithThePeriodTheCategoriesAndTheAccounts(int which)
    {
        Add(1m,    [_holiday], _main,    _food, At(2026, 11, 20));
        Add(10m,   [_holiday], _main,    _food, At(2026, 12, 20));
        Add(100m,  [_holiday], _main,    _cars, At(2026, 12, 21));
        Add(1000m, [_holiday], _savings, _food, At(2026, 12, 22));
        Add(10000m, [_work],   _main,    _food, At(2026, 12, 23));

        var filter = new ReportFilter(
            ReportPeriod.ThisMonth, new CategoryFilter([_food], false), new AccountFilter([_main]), new TagFilter([_holiday]));

        Assert.Equal(10m, await TotalOf(Report(Agent(), which, filter)));
    }

    [Fact]
    public async Task TheDaysOfTheFirstAndTheLastTransactionAreThoseOfTheMatchingOnes()
    {
        Add(1m, [_holiday],        at: At(2010, 1, 1));
        Add(1m, [_work],           at: At(2020, 5, 5));
        Add(1m, [_holiday, _work], at: At(2021, 6, 6));
        Add(1m, [],                at: At(2035, 1, 1));

        var holiday = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter(TagMatch.Any, _holiday));
        var work    = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter(TagMatch.Any, _work));
        var both    = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter(TagMatch.All, _holiday, _work));

        Assert.Equal(new DaySpan(new DateOnly(2010, 1, 1), new DateOnly(2021, 6, 6)), holiday.Value);
        Assert.Equal(new DaySpan(new DateOnly(2020, 5, 5), new DateOnly(2021, 6, 6)), work.Value);
        Assert.Equal(new DaySpan(new DateOnly(2021, 6, 6), new DateOnly(2021, 6, 6)), both.Value);
    }

    [Fact]
    public async Task TheDaysAreThoseOfAllTheTransactions_WhenNoTagIsChosen()
    {
        Add(1m, [_holiday], at: At(2010, 1, 1));
        Add(1m, [],         at: At(2035, 1, 1));

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, ReportFilter.AllTime);

        Assert.Equal(new DaySpan(new DateOnly(2010, 1, 1), new DateOnly(2035, 1, 1)), result.Value);
    }

    [Fact]
    public async Task ThereAreNoDays_WhenNoTransactionMatches()
    {
        Add(1m, [_holiday]);

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter(TagMatch.Any, _work));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }
}
