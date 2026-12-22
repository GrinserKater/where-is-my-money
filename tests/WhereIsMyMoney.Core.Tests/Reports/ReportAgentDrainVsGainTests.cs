using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The report "Drain vs Gain" (#96): per currency the money spent, the money received and the difference, never converted.</summary>
public class ReportAgentDrainVsGainTests : IDisposable
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    private readonly Guid _eurMain = Guid.CreateVersion7();
    private readonly Guid _eurSav  = Guid.CreateVersion7();
    private readonly Guid _chf     = Guid.CreateVersion7();
    private readonly Guid _pln     = Guid.CreateVersion7();
    private readonly Guid _food    = Guid.CreateVersion7();
    private readonly Guid _cars    = Guid.CreateVersion7();
    private readonly Guid _lidl    = Guid.CreateVersion7();
    private readonly Guid _holiday = Guid.CreateVersion7();
    private readonly Guid _work    = Guid.CreateVersion7();

    public ReportAgentDrainVsGainTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro",  Symbol = "€" },
            new CurrencyEntity     { Code = "CHF", Name = "Franc", Symbol = "CHF" },
            new CurrencyEntity     { Code = "PLN", Name = "Zloty", Symbol = "zł" },
            new AccountEntity      { Id = _eurMain, Name = "Main",    CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _eurSav,  Name = "Savings", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1 },
            new AccountEntity      { Id = _chf,     Name = "Franc",   CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 2 },
            new AccountEntity      { Id = _pln,     Name = "Zloty",   CurrencyCode = "PLN", InitialBalance = 0m, SortOrder = 3 },
            new CategoryEntity     { Id = _food, Name = "Food" },
            new CategoryEntity     { Id = _cars, Name = "Cars" },
            new CounterpartyEntity { Id = _lidl, Name = "Lidl", Kind = "Payee" },
            new TagEntity          { Id = _holiday, Name = "holiday" },
            new TagEntity          { Id = _work,    Name = "work" });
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

    private void Add(
        decimal amount, string type, Guid? account = null, Guid? category = null, DateTimeOffset? at = null, params Guid[] tags)
    {
        var acc  = account ?? _eurMain;
        var date = at ?? At(2026, 12, 15);
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = acc,
            Type                 = type,
            Amount               = amount,
            ConvertedAmount      = amount,
            CurrencyCode         = CurrencyOf(acc),
            AccountCurrencyCode  = CurrencyOf(acc),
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
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private ReportAgent Agent() => new(
        new TransactionRepository(_context), new CategoryRepository(_context), new CounterpartyRepository(_context),
        new FixedTimeProvider(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), Zone));

    private async Task<IReadOnlyList<BalanceFacet>> Balances(ReportFilter? filter = null)
    {
        var result = await Agent().FetchDrainVsGainAsync(filter ?? ReportFilter.AllTime);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    // ── the facet ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheDifference_IsTheMoneyReceivedLessTheMoneySpent()
    {
        Assert.Equal(70m,   new BalanceFacet { CurrencyCode = "EUR", Spent = 30m, Received = 100m }.Difference);
        Assert.Equal(-70m,  new BalanceFacet { CurrencyCode = "EUR", Spent = 100m, Received = 30m }.Difference);
        Assert.Equal(0m,    new BalanceFacet { CurrencyCode = "EUR", Spent = 50m, Received = 50m }.Difference);
    }

    // ── what counts ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WithNothing_ThereIsNoCard()
    {
        Assert.Empty(await Balances());
    }

    [Fact]
    public async Task ASpentAndAReceived_AddUpPerCurrency()
    {
        Add(10m,  "Expense");
        Add(20m,  "Expense", _eurSav);
        Add(100m, "Income");
        Add(5m,   "Income",  _eurSav);

        var eur = Assert.Single(await Balances());

        Assert.Equal("EUR", eur.CurrencyCode);
        Assert.Equal(30m,  eur.Spent);
        Assert.Equal(105m, eur.Received);
        Assert.Equal(75m,  eur.Difference);
    }

    [Fact]
    public async Task OnlyExpensesCountAsSpent_AndOnlyIncomeAsReceived_NotTransfersOrBalanceAdjustments()
    {
        Add(10m,   "Expense");
        Add(100m,  "Income");
        Add(1000m, "Transfer");
        Add(10000m, "BalanceAdjustment");

        var eur = Assert.Single(await Balances());

        Assert.Equal(10m,  eur.Spent);
        Assert.Equal(100m, eur.Received);
    }

    [Fact]
    public async Task EveryCurrencyHasItsOwnCard_NeverConverted()
    {
        Add(10m,  "Expense", _eurMain);
        Add(100m, "Income",  _eurMain);
        Add(7m,   "Expense", _chf);
        Add(3m,   "Income",  _chf);

        var cards = await Balances();

        Assert.Equal(2, cards.Count);
        Assert.Equal((10m, 100m), (cards.Single(c => c.CurrencyCode == "EUR").Spent, cards.Single(c => c.CurrencyCode == "EUR").Received));
        Assert.Equal((7m, 3m),    (cards.Single(c => c.CurrencyCode == "CHF").Spent, cards.Single(c => c.CurrencyCode == "CHF").Received));
    }

    [Fact]
    public async Task ACurrencyWithOnlyExpenses_HasNothingReceived_AndTheOtherWayRound()
    {
        Add(10m,  "Expense", _chf);
        Add(100m, "Income",  _pln);

        var cards = await Balances();

        var chf = cards.Single(c => c.CurrencyCode == "CHF");
        Assert.Equal(10m, chf.Spent);
        Assert.Equal(0m,  chf.Received);
        Assert.Equal(-10m, chf.Difference);

        var pln = cards.Single(c => c.CurrencyCode == "PLN");
        Assert.Equal(0m,   pln.Spent);
        Assert.Equal(100m, pln.Received);
        Assert.Equal(100m, pln.Difference);
    }

    [Fact]
    public async Task ACurrencyWithNothingSpentAndNothingReceived_HasNoCard()
    {
        Add(10m,  "Expense", _eurMain);
        Add(500m, "Transfer", _chf);          // only a transfer: nothing to compare in CHF
        Add(1m,   "Expense", _pln, at: At(2020, 1, 1));   // PLN has something, but not in the period

        var cards = await Balances(new ReportFilter(ReportPeriod.ThisMonth));

        Assert.Equal(["EUR"], cards.Select(c => c.CurrencyCode));
    }

    // ── the order ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheCards_AreInTheOrderOfWhatWasSpentAndReceivedTogether_ThenOfTheCode()
    {
        Add(10m,  "Expense", _eurMain);   // 10 + 5 = 15
        Add(5m,   "Income",  _eurMain);
        Add(100m, "Income",  _pln);       // 100
        Add(40m,  "Expense", _chf);       // 40 + 60 = 100: the same as PLN, so by the code
        Add(60m,  "Income",  _chf);

        var cards = await Balances();

        Assert.Equal(["CHF", "PLN", "EUR"], cards.Select(c => c.CurrencyCode));
    }

    // ── the period and the filters ──────────────────────────────────────────────────────

    [Fact]
    public async Task OnlyTheTransactionsOfThePeriodCount()
    {
        Add(1m,  "Expense", at: At(2026, 11, 20));
        Add(10m, "Expense", at: At(2026, 12, 20));
        Add(2m,  "Income",  at: At(2026, 11, 20));
        Add(20m, "Income",  at: At(2026, 12, 20));

        var eur = Assert.Single(await Balances(new ReportFilter(ReportPeriod.ThisMonth)));

        Assert.Equal(10m, eur.Spent);
        Assert.Equal(20m, eur.Received);
    }

    [Fact]
    public async Task TheCategoriesNarrowBothSides()
    {
        Add(1m,   "Expense", category: _food);
        Add(10m,  "Expense", category: _cars);
        Add(100m, "Income",  category: _food);
        Add(1000m, "Income", category: _cars);

        var eur = Assert.Single(await Balances(new ReportFilter(ReportPeriod.AllTime, new CategoryFilter([_food], false))));

        Assert.Equal(1m,   eur.Spent);
        Assert.Equal(100m, eur.Received);
    }

    [Fact]
    public async Task TheAccountsNarrowBothSides()
    {
        Add(1m,   "Expense", _eurMain);
        Add(10m,  "Expense", _eurSav);
        Add(100m, "Income",  _eurMain);
        Add(1000m, "Income", _eurSav);

        var eur = Assert.Single(await Balances(new ReportFilter(ReportPeriod.AllTime, CategoryFilter.None, new AccountFilter([_eurSav]))));

        Assert.Equal(10m,   eur.Spent);
        Assert.Equal(1000m, eur.Received);
    }

    [Fact]
    public async Task TheTagsNarrowBothSides_AnyOrAll()
    {
        Add(1m,    "Expense", tags: [_holiday]);
        Add(10m,   "Expense", tags: [_holiday, _work]);
        Add(100m,  "Income",  tags: [_work]);
        Add(1000m, "Income",  tags: [_holiday, _work]);
        Add(5m,    "Income");

        ReportFilter With(TagFilter tags) => new(ReportPeriod.AllTime, CategoryFilter.None, AccountFilter.None, tags);

        var any = Assert.Single(await Balances(With(new TagFilter([_holiday]))));
        Assert.Equal((11m, 1000m), (any.Spent, any.Received));

        var all = Assert.Single(await Balances(With(new TagFilter([_holiday, _work], TagMatch.All))));
        Assert.Equal((10m, 1000m), (all.Spent, all.Received));

        var either = Assert.Single(await Balances(With(new TagFilter([_holiday, _work]))));
        Assert.Equal((11m, 1100m), (either.Spent, either.Received));   // each transaction once
    }

    [Fact]
    public async Task TheFiltersWorkTogether()
    {
        Add(1m,   "Expense", _eurMain, _food, At(2026, 11, 20), _holiday);
        Add(10m,  "Expense", _eurMain, _food, At(2026, 12, 20), _holiday);
        Add(100m, "Expense", _eurSav,  _food, At(2026, 12, 20), _holiday);
        Add(1000m, "Income", _eurMain, _food, At(2026, 12, 21), _holiday);
        Add(10000m, "Income", _eurMain, _cars, At(2026, 12, 21), _holiday);
        Add(100000m, "Income", _eurMain, _food, At(2026, 12, 21), _work);

        var filter = new ReportFilter(
            ReportPeriod.ThisMonth, new CategoryFilter([_food], false), new AccountFilter([_eurMain]), new TagFilter([_holiday]));

        var eur = Assert.Single(await Balances(filter));

        Assert.Equal((10m, 1000m), (eur.Spent, eur.Received));
    }

    [Fact]
    public async Task TheTotals_AreThoseOfTheReportsByCategory()
    {
        Add(10m,  "Expense", category: _food);
        Add(20m,  "Expense", category: _cars);
        Add(5m,   "Expense");
        Add(100m, "Income",  category: _food);
        Add(7m,   "Income");
        Add(3m,   "Expense", _chf);
        var filter = new ReportFilter(ReportPeriod.AllTime);
        var agent  = Agent();

        var cards = await Balances(filter);
        var drain = (await agent.FetchDrainByCategoryAsync(filter, false)).Value!;
        var gain  = (await agent.FetchGainByCategoryAsync(filter, false)).Value!;

        foreach (var card in cards)
        {
            Assert.Equal(drain.SingleOrDefault(c => c.CurrencyCode == card.CurrencyCode)?.Total ?? 0m, card.Spent);
            Assert.Equal(gain.SingleOrDefault(c => c.CurrencyCode == card.CurrencyCode)?.Total ?? 0m, card.Received);
        }
    }

    // ── the days of "All time" ──────────────────────────────────────────────────────────

    [Fact]
    public async Task TheDays_CoverExpensesAndIncomeTogether()
    {
        Add(1m, "Expense", at: At(2012, 1, 1));
        Add(1m, "Expense", at: At(2020, 5, 5));
        Add(1m, "Income",  at: At(2010, 3, 3));
        Add(1m, "Income",  at: At(2030, 7, 7));

        var result = await Agent().FetchDrainVsGainDaysAsync(ReportFilter.AllTime);

        Assert.Equal(new DaySpan(new DateOnly(2010, 3, 3), new DateOnly(2030, 7, 7)), result.Value);
    }

    [Fact]
    public async Task TheDays_WhenOnlyOneTypeHasTransactions_AreThoseOfThatType()
    {
        Add(1m, "Expense", at: At(2012, 1, 1));
        Add(1m, "Expense", at: At(2020, 5, 5));

        var result = await Agent().FetchDrainVsGainDaysAsync(ReportFilter.AllTime);

        Assert.Equal(new DaySpan(new DateOnly(2012, 1, 1), new DateOnly(2020, 5, 5)), result.Value);
    }

    [Fact]
    public async Task TheDays_IgnoreTransfersAndBalanceAdjustments()
    {
        Add(1m, "Expense", at: At(2015, 1, 1));
        Add(1m, "Transfer", at: At(2001, 1, 1));
        Add(1m, "BalanceAdjustment", at: At(2040, 1, 1));

        var result = await Agent().FetchDrainVsGainDaysAsync(ReportFilter.AllTime);

        Assert.Equal(new DaySpan(new DateOnly(2015, 1, 1), new DateOnly(2015, 1, 1)), result.Value);
    }

    [Fact]
    public async Task TheDays_FollowTheFilters()
    {
        Add(1m, "Expense", _eurMain, _food, At(2010, 1, 1), _holiday);
        Add(1m, "Income",  _eurMain, _food, At(2011, 1, 1), _holiday);
        Add(1m, "Expense", _eurSav,  _food, At(2005, 1, 1), _holiday);   // another account
        Add(1m, "Income",  _eurMain, _cars, At(2040, 1, 1), _holiday);   // another category
        Add(1m, "Income",  _eurMain, _food, At(2050, 1, 1), _work);      // another tag

        var filter = new ReportFilter(
            ReportPeriod.AllTime, new CategoryFilter([_food], false), new AccountFilter([_eurMain]), new TagFilter([_holiday]));

        var result = await Agent().FetchDrainVsGainDaysAsync(filter);

        Assert.Equal(new DaySpan(new DateOnly(2010, 1, 1), new DateOnly(2011, 1, 1)), result.Value);
    }

    [Fact]
    public async Task ThereAreNoDays_WhenNothingMatches()
    {
        Add(1m, "Transfer");

        var result = await Agent().FetchDrainVsGainDaysAsync(ReportFilter.AllTime);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    // ── when the data cannot be read ────────────────────────────────────────────────────

    [Fact]
    public async Task WhenTheDatabaseFails_TheReportAndTheDaysFail_InsteadOfShowingNothing()
    {
        Add(1m, "Expense");
        var agent = Agent();
        _connection.Close();

        var report = await agent.FetchDrainVsGainAsync(ReportFilter.AllTime);
        var days   = await agent.FetchDrainVsGainDaysAsync(ReportFilter.AllTime);

        Assert.False(report.IsSuccess);
        Assert.False(days.IsSuccess);
    }
}
