using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The filter by categories (#87) in every report: drain and gain, by category and by counterparty, and in the days of "All time".</summary>
public class ReportAgentCategoryFilterTests : IDisposable
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    private readonly Guid _eur  = Guid.CreateVersion7();
    private readonly Guid _food = Guid.CreateVersion7();
    private readonly Guid _cars = Guid.CreateVersion7();
    private readonly Guid _fuel = Guid.CreateVersion7();
    private readonly Guid _lidl = Guid.CreateVersion7();

    public ReportAgentCategoryFilterTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity      { Id = _eur, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new CategoryEntity     { Id = _food, Name = "Food" },
            new CategoryEntity     { Id = _cars, Name = "Cars" },
            new CategoryEntity     { Id = _fuel, Name = "Fuel", ParentId = _cars },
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
    private void Add(decimal amount, Guid? category, DateTimeOffset? at = null)
    {
        var date = at ?? At(2026, 12, 15);
        foreach (var type in new[] { "Expense", "Income" })
        {
            _context.Add(new TransactionEntity
            {
                Id                   = Guid.CreateVersion7(),
                AccountId            = _eur,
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

    private static ReportFilter Filter(params Guid[] categories) => new(ReportPeriod.AllTime, new CategoryFilter(categories, false));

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
    public async Task EveryReportCountsOnlyTheChosenCategories(int which)
    {
        Add(1m,   _food);
        Add(10m,  _cars);
        Add(100m, _fuel);
        Add(1000m, null);

        Assert.Equal(1111m, await TotalOf(Report(Agent(), which, ReportFilter.AllTime)));
        Assert.Equal(10m,   await TotalOf(Report(Agent(), which, Filter(_cars))));     // not the subcategory
        Assert.Equal(110m,  await TotalOf(Report(Agent(), which, Filter(_cars, _fuel))));
        Assert.Equal(1000m, await TotalOf(Report(Agent(), which, new ReportFilter(ReportPeriod.AllTime, new CategoryFilter([], true)))));
        Assert.Equal(1001m, await TotalOf(Report(Agent(), which, new ReportFilter(ReportPeriod.AllTime, new CategoryFilter([_food], true)))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task TheFilterWorksTogetherWithThePeriod(int which)
    {
        Add(1m,  _food, At(2026, 11, 20));
        Add(10m, _food, At(2026, 12, 20));
        Add(100m, _cars, At(2026, 12, 21));

        var thisMonthFood = new ReportFilter(ReportPeriod.ThisMonth, new CategoryFilter([_food], false));

        Assert.Equal(10m, await TotalOf(Report(Agent(), which, thisMonthFood)));
    }

    [Fact]
    public async Task TheGroupingOfSubcategoriesCountsOnlyTheChosenOnes()
    {
        Add(10m,  _cars);
        Add(100m, _fuel);

        var result = await Agent().FetchDrainByCategoryAsync(Filter(_fuel), true);

        var facet = Assert.Single(result.Value!);
        Assert.Equal(100m, facet.Total);
        Assert.Equal("Cars", Assert.Single(facet.Rows).Name);   // the fuel counts in its category of the top level
    }

    [Fact]
    public async Task TheDaysOfTheFirstAndTheLastTransactionAreThoseOfTheChosenCategories()
    {
        Add(1m, _food, At(2010, 1, 1));
        Add(1m, _cars, At(2020, 5, 5));
        Add(1m, _cars, At(2021, 6, 6));
        Add(1m, _food, At(2035, 1, 1));

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter(_cars));

        Assert.Equal(new DaySpan(new DateOnly(2020, 5, 5), new DateOnly(2021, 6, 6)), result.Value);
    }

    [Fact]
    public async Task TheDaysAreThoseOfAllTheTransactions_WhenNoCategoryIsChosen()
    {
        Add(1m, _food, At(2010, 1, 1));
        Add(1m, _cars, At(2035, 1, 1));

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, ReportFilter.AllTime);

        Assert.Equal(new DaySpan(new DateOnly(2010, 1, 1), new DateOnly(2035, 1, 1)), result.Value);
    }

    [Fact]
    public async Task ThereAreNoDays_WhenTheChosenCategoriesHaveNoTransactions()
    {
        Add(1m, _food);

        var result = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter(_cars));

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }
}
