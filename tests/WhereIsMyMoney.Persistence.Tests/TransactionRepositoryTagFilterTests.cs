using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// The filter by tags of the reports (#89): with "any" a transaction counts when it has at least one of the chosen tags, with "all" when it has
/// every one of them, and in both cases it counts once; it works for every sum of the reports and together with the other filters.
/// </summary>
public class TransactionRepositoryTagFilterTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _main    = Guid.CreateVersion7();
    private readonly Guid _savings = Guid.CreateVersion7();
    private readonly Guid _food    = Guid.CreateVersion7();
    private readonly Guid _cars    = Guid.CreateVersion7();
    private readonly Guid _lidl    = Guid.CreateVersion7();
    private readonly Guid _holiday = Guid.CreateVersion7();
    private readonly Guid _work    = Guid.CreateVersion7();
    private readonly Guid _gift    = Guid.CreateVersion7();   // archived

    private static readonly DateTimeOffset Jan = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Feb = new(2026, 2, 15, 12, 0, 0, TimeSpan.Zero);

    public TransactionRepositoryTagFilterTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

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

    private void Add(decimal amount, Guid[] tags, string type = "Expense", Guid? account = null, Guid? category = null, DateTimeOffset? at = null)
    {
        var date = at ?? Jan;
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
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private static TransactionTagFilter Any(params Guid[] tags) => new(tags, MatchAll: false);

    private static TransactionTagFilter All(params Guid[] tags) => new(tags, MatchAll: true);

    private async Task<decimal> ByCategory(
        TransactionTagFilter? tags, string type = "Expense", long? from = null, long? to = null,
        TransactionCategoryFilter? categories = null, IReadOnlyCollection<Guid>? accounts = null)
    {
        var result = await _repository.FetchSumsByCategoryAsync(type, from, to, categories, accounts, tags);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Sum(s => s.Total);
    }

    private async Task<decimal> ByCounterparty(TransactionTagFilter? tags, string type = "Expense")
    {
        var result = await _repository.FetchSumsByCounterpartyAsync(type, null, null, null, null, tags);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Sum(s => s.Total);
    }

    private async Task<TransactionDateRange?> Range(TransactionTagFilter? tags, string type = "Expense")
    {
        var result = await _repository.FetchDateRangeAsync(type, null, null, tags);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    /// <summary>1 has no tag, 10 has holiday, 100 has work, 1000 has holiday and work, 10000 has holiday, work and gift.</summary>
    private void AddFive()
    {
        Add(1m,     []);
        Add(10m,    [_holiday]);
        Add(100m,   [_work]);
        Add(1000m,  [_holiday, _work]);
        Add(10000m, [_holiday, _work, _gift]);
    }

    // ── no filter ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WithNoFilter_EveryTransactionCounts_WithOrWithoutTags()
    {
        AddFive();

        Assert.Equal(11111m, await ByCategory(null));
    }

    [Fact]
    public async Task WithNoTagChosen_EveryTransactionCounts_InBothModes()
    {
        AddFive();

        Assert.Equal(11111m, await ByCategory(Any()));
        Assert.Equal(11111m, await ByCategory(All()));
    }

    // ── "any of the tags" ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Any_OneTag_CountsTheTransactionsThatHaveIt()
    {
        AddFive();

        Assert.Equal(11010m, await ByCategory(Any(_holiday)));   // 10 + 1000 + 10000
        Assert.Equal(11100m, await ByCategory(Any(_work)));      // 100 + 1000 + 10000
        Assert.Equal(10000m, await ByCategory(Any(_gift)));      // an archived tag works too
    }

    [Fact]
    public async Task Any_SeveralTags_CountsEveryTransactionThatHasAtLeastOne_ButOnlyOnce()
    {
        AddFive();

        Assert.Equal(11110m, await ByCategory(Any(_holiday, _work)));         // 10 + 100 + 1000 + 10000: not twice
        Assert.Equal(11110m, await ByCategory(Any(_holiday, _work, _gift)));  // 10000 has all three: still once
    }

    [Fact]
    public async Task Any_ATagThatNobodyHas_CountsNothing()
    {
        AddFive();

        Assert.Equal(0m, await ByCategory(Any(Guid.CreateVersion7())));
    }

    [Fact]
    public async Task Any_ATransactionWithoutTags_NeverCounts()
    {
        Add(1m, []);

        Assert.Equal(0m, await ByCategory(Any(_holiday)));
    }

    // ── "all of the tags" ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task All_OneTag_IsTheSameAsAny()
    {
        AddFive();

        Assert.Equal(11010m, await ByCategory(All(_holiday)));
        Assert.Equal(11100m, await ByCategory(All(_work)));
    }

    [Fact]
    public async Task All_SeveralTags_CountsOnlyTheTransactionsThatHaveEveryOne_AndOnlyOnce()
    {
        AddFive();

        Assert.Equal(11000m, await ByCategory(All(_holiday, _work)));         // 1000 + 10000
        Assert.Equal(10000m, await ByCategory(All(_holiday, _work, _gift)));  // only 10000
    }

    [Fact]
    public async Task All_ATransactionWithMoreTagsThanChosen_Counts()
    {
        Add(5m, [_holiday, _work, _gift]);

        Assert.Equal(5m, await ByCategory(All(_holiday)));
        Assert.Equal(5m, await ByCategory(All(_holiday, _gift)));
    }

    [Fact]
    public async Task All_ATagThatNobodyHas_CountsNothing()
    {
        AddFive();

        Assert.Equal(0m, await ByCategory(All(_holiday, Guid.CreateVersion7())));
    }

    [Fact]
    public async Task All_ATagThatIsChosenTwice_IsOneTag()
    {
        AddFive();

        Assert.Equal(11010m, await ByCategory(All(_holiday, _holiday)));
        Assert.Equal(11000m, await ByCategory(All(_holiday, _work, _work)));
    }

    // ── together with the other filters ─────────────────────────────────────────────────

    [Fact]
    public async Task OnlyTheTypeThatIsAskedForCounts()
    {
        Add(1m,   [_holiday], "Expense");
        Add(10m,  [_holiday], "Income");
        Add(100m, [_holiday], "Transfer");

        Assert.Equal(1m,  await ByCategory(Any(_holiday), "Expense"));
        Assert.Equal(10m, await ByCategory(Any(_holiday), "Income"));
    }

    [Fact]
    public async Task TheFilterWorksTogetherWithThePeriod()
    {
        Add(1m,  [_holiday], at: Jan);
        Add(10m, [_holiday], at: Feb);
        Add(100m, [_work],   at: Feb);

        var from = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

        Assert.Equal(10m, await ByCategory(Any(_holiday), from: from));
    }

    [Fact]
    public async Task TheFilterWorksTogetherWithTheCategoriesAndTheAccounts()
    {
        Add(1m,    [_holiday], category: _food, account: _main);
        Add(10m,   [_holiday], category: _cars, account: _main);
        Add(100m,  [_holiday], category: _food, account: _savings);
        Add(1000m, [_work],    category: _food, account: _main);

        var food = new TransactionCategoryFilter([_food], false);

        Assert.Equal(1m,   await ByCategory(Any(_holiday), categories: food, accounts: [_main]));
        Assert.Equal(101m, await ByCategory(Any(_holiday), categories: food));
        Assert.Equal(11m,  await ByCategory(Any(_holiday), accounts: [_main]));
        Assert.Equal(1111m, await ByCategory(Any(_holiday, _work)));
    }

    [Fact]
    public async Task TheSumsStayPerCategory()
    {
        Add(1m,  [_holiday, _work], category: _food);
        Add(10m, [_holiday],        category: _cars);

        var result = await _repository.FetchSumsByCategoryAsync("Expense", null, null, null, null, Any(_holiday, _work));

        Assert.Equal(1m,  result.Value!.Single(s => s.CategoryId == _food).Total);
        Assert.Equal(10m, result.Value!.Single(s => s.CategoryId == _cars).Total);
    }

    // ── by counterparty and the dates ───────────────────────────────────────────────────

    [Fact]
    public async Task ByCounterparty_TheTagsFilterTheSameWay()
    {
        AddFive();

        Assert.Equal(11111m, await ByCounterparty(null));
        Assert.Equal(11111m, await ByCounterparty(Any()));
        Assert.Equal(11010m, await ByCounterparty(Any(_holiday)));
        Assert.Equal(11110m, await ByCounterparty(Any(_holiday, _work)));
        Assert.Equal(11000m, await ByCounterparty(All(_holiday, _work)));
        Assert.Equal(0m,     await ByCounterparty(Any(Guid.CreateVersion7())));
    }

    [Fact]
    public async Task TheDates_AreThoseOfTheTransactionsThatMatch()
    {
        Add(1m, [_holiday], at: Jan);
        Add(1m, [_work],    at: Feb);
        Add(1m, [],         at: new DateTimeOffset(2030, 5, 5, 12, 0, 0, TimeSpan.Zero));
        Add(1m, [_holiday, _work], at: new DateTimeOffset(2028, 3, 3, 12, 0, 0, TimeSpan.Zero));

        var all      = await Range(null);
        var holiday  = await Range(Any(_holiday));
        var work     = await Range(Any(_work));
        var both     = await Range(All(_holiday, _work));
        var nobody   = await Range(Any(Guid.CreateVersion7()));

        Assert.Equal(new DateTimeOffset(2030, 5, 5, 12, 0, 0, TimeSpan.Zero).UtcTicks, all!.LastTicks);
        Assert.Equal(Jan.UtcTicks, holiday!.FirstTicks);
        Assert.Equal(new DateTimeOffset(2028, 3, 3, 12, 0, 0, TimeSpan.Zero).UtcTicks, holiday.LastTicks);
        Assert.Equal(Feb.UtcTicks, work!.FirstTicks);
        Assert.Equal(new DateTimeOffset(2028, 3, 3, 12, 0, 0, TimeSpan.Zero).UtcTicks, work.LastTicks);
        Assert.Equal(new DateTimeOffset(2028, 3, 3, 12, 0, 0, TimeSpan.Zero).UtcTicks, both!.FirstTicks);
        Assert.Equal(both.FirstTicks, both.LastTicks);
        Assert.Null(nobody);
    }

    // ── the filter itself ───────────────────────────────────────────────────────────────

    [Fact]
    public void AFilterWithoutTags_IsEmpty_InBothModes()
    {
        Assert.True(Any().IsEmpty);
        Assert.True(All().IsEmpty);
        Assert.False(Any(_holiday).IsEmpty);
        Assert.False(All(_holiday).IsEmpty);
    }
}
