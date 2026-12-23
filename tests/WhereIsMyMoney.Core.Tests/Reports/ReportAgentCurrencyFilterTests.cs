using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The filter by currencies (#111) in every report: drain and gain, by category and by counterparty, "Drain vs Gain", and in the days of "All time".</summary>
public class ReportAgentCurrencyFilterTests : IDisposable
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    private readonly Guid _eur  = Guid.CreateVersion7();
    private readonly Guid _chf  = Guid.CreateVersion7();
    private readonly Guid _pln  = Guid.CreateVersion7();   // archived
    private readonly Guid _food = Guid.CreateVersion7();
    private readonly Guid _cars = Guid.CreateVersion7();
    private readonly Guid _lidl = Guid.CreateVersion7();

    public ReportAgentCurrencyFilterTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro",  Symbol = "€" },
            new CurrencyEntity     { Code = "CHF", Name = "Franc", Symbol = "CHF" },
            new CurrencyEntity     { Code = "PLN", Name = "Zloty", Symbol = "zł" },
            new AccountEntity      { Id = _eur, Name = "Main",  CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _chf, Name = "Franc", CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 1 },
            new AccountEntity      { Id = _pln, Name = "Zloty", CurrencyCode = "PLN", InitialBalance = 0m, SortOrder = 2, IsArchived = true },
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

    private string CurrencyOf(Guid account) => account == _chf ? "CHF" : account == _pln ? "PLN" : "EUR";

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
        }
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private ReportAgent Agent() => new(
        new TransactionRepository(_context), new CategoryRepository(_context), new CounterpartyRepository(_context),
        new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), Zone));

    private static ReportFilter Filter(params string[] currencies) =>
        new(ReportPeriod.AllTime, CategoryFilter.None, AccountFilter.None, TagFilter.None, new CurrencyFilter(currencies));

    private static Task<Result<IReadOnlyList<CurrencyFacet>>> Report(IReportAgent agent, int which, ReportFilter filter) => which switch
    {
        0 => agent.FetchDrainByCategoryAsync(filter, false),
        1 => agent.FetchGainByCategoryAsync(filter, false),
        2 => agent.FetchDrainByCounterpartyAsync(filter),
        3 => agent.FetchGainByCounterpartyAsync(filter),
        _ => throw new ArgumentOutOfRangeException(nameof(which)),
    };

    private static async Task<Dictionary<string, decimal>> TotalsOf(Task<Result<IReadOnlyList<CurrencyFacet>>> report)
    {
        var result = await report;
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.ToDictionary(c => c.CurrencyCode, c => c.Total);
    }

    [Theory]
    [InlineData(0)]   // drain by category
    [InlineData(1)]   // gain by category
    [InlineData(2)]   // drain by counterparty
    [InlineData(3)]   // gain by counterparty
    public async Task EveryReportCountsOnlyTheChosenCurrencies_AndTheOtherCardsDisappear(int which)
    {
        Add(1m,   _eur);
        Add(10m,  _chf);
        Add(100m, _pln);

        var all = await TotalsOf(Report(Agent(), which, ReportFilter.AllTime));
        Assert.Equal(3, all.Count);
        Assert.Equal(3, (await TotalsOf(Report(Agent(), which, Filter()))).Count);

        var eur = await TotalsOf(Report(Agent(), which, Filter("EUR")));
        Assert.Equal(new Dictionary<string, decimal> { ["EUR"] = 1m }, eur);

        var two = await TotalsOf(Report(Agent(), which, Filter("CHF", "PLN")));
        Assert.Equal(new Dictionary<string, decimal> { ["CHF"] = 10m, ["PLN"] = 100m }, two);

        Assert.Empty(await TotalsOf(Report(Agent(), which, Filter("USD"))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task TheFilterWorksTogetherWithThePeriodTheCategoriesAndTheAccounts(int which)
    {
        Add(1m,    _eur, _food, At(2026, 11, 20));
        Add(10m,   _eur, _food, At(2026, 12, 20));
        Add(100m,  _eur, _cars, At(2026, 12, 21));
        Add(1000m, _chf, _food, At(2026, 12, 22));

        var filter = new ReportFilter(
            ReportPeriod.ThisMonth, new CategoryFilter([_food], false), new AccountFilter([_eur, _chf]), TagFilter.None, new CurrencyFilter(["EUR"]));

        Assert.Equal(new Dictionary<string, decimal> { ["EUR"] = 10m }, await TotalsOf(Report(Agent(), which, filter)));
    }

    [Fact]
    public async Task DrainVsGain_ShowsOnlyTheCardsOfTheChosenCurrencies()
    {
        Add(1m,   _eur);
        Add(10m,  _chf);

        var all = await Agent().FetchDrainVsGainAsync(ReportFilter.AllTime);
        var chf = await Agent().FetchDrainVsGainAsync(Filter("CHF"));
        var none = await Agent().FetchDrainVsGainAsync(Filter("USD"));

        Assert.Equal(2, all.Value!.Count);
        var card = Assert.Single(chf.Value!);
        Assert.Equal("CHF", card.CurrencyCode);
        Assert.Equal((10m, 10m), (card.Spent, card.Received));
        Assert.Empty(none.Value!);
    }

    [Fact]
    public async Task TheDaysOfTheFirstAndTheLastTransaction_AreThoseOfTheChosenCurrencies()
    {
        Add(1m, _eur, at: At(2010, 1, 1));
        Add(1m, _eur, at: At(2012, 6, 6));
        Add(1m, _chf, at: At(2001, 1, 1));
        Add(1m, _pln, at: At(2035, 1, 1));

        var eur  = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter("EUR"));
        var both = await Agent().FetchTransactionDaysAsync(TransactionType.Income, Filter("EUR", "PLN"));
        var all  = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, ReportFilter.AllTime);
        var vs   = await Agent().FetchDrainVsGainDaysAsync(Filter("EUR"));
        var none = await Agent().FetchTransactionDaysAsync(TransactionType.Expense, Filter("USD"));

        Assert.Equal(new DaySpan(new DateOnly(2010, 1, 1), new DateOnly(2012, 6, 6)), eur.Value);
        Assert.Equal(new DaySpan(new DateOnly(2010, 1, 1), new DateOnly(2035, 1, 1)), both.Value);
        Assert.Equal(new DaySpan(new DateOnly(2001, 1, 1), new DateOnly(2035, 1, 1)), all.Value);
        Assert.Equal(new DaySpan(new DateOnly(2010, 1, 1), new DateOnly(2012, 6, 6)), vs.Value);
        Assert.True(none.IsSuccess);
        Assert.Null(none.Value);
    }
}
