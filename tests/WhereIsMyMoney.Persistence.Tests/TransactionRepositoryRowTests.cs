using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// The transactions that make up one row of a report (#24): what the sums of the reports count for that row, as a list: one type, one currency of
/// the account, the period and the filters of the sums, newest first, in pages, with the count and the total of the whole row.
/// </summary>
public class TransactionRepositoryRowTests : IDisposable
{
    private static readonly DateTimeOffset Day1 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _eur1 = Guid.CreateVersion7();
    private readonly Guid _eur2 = Guid.CreateVersion7();
    private readonly Guid _chf  = Guid.CreateVersion7();
    private readonly Guid _food = Guid.CreateVersion7();
    private readonly Guid _cars = Guid.CreateVersion7();
    private readonly Guid _fuel = Guid.CreateVersion7();
    private readonly Guid _lidl = Guid.CreateVersion7();
    private readonly Guid _shell = Guid.CreateVersion7();
    private readonly Guid _tagA = Guid.CreateVersion7();
    private readonly Guid _tagB = Guid.CreateVersion7();

    public TransactionRepositoryRowTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro",  Symbol = "€" },
            new CurrencyEntity     { Code = "CHF", Name = "Franc", Symbol = "Fr" },
            new AccountEntity      { Id = _eur1, Name = "Main",  CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _eur2, Name = "Other", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1 },
            new AccountEntity      { Id = _chf,  Name = "Swiss", CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 2 },
            new CategoryEntity     { Id = _food, Name = "Food" },
            new CategoryEntity     { Id = _cars, Name = "Cars" },
            new CategoryEntity     { Id = _fuel, Name = "Fuel", ParentId = _cars },
            new CounterpartyEntity { Id = _lidl,  Name = "Lidl",  Kind = "Payee" },
            new CounterpartyEntity { Id = _shell, Name = "Shell", Kind = "Payee" },
            new TagEntity          { Id = _tagA, Name = "a" },
            new TagEntity          { Id = _tagB, Name = "b" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Guid Add(Guid account, decimal amount, Guid? category = null, Guid? counterparty = null, string type = "Expense",
        string accountCurrency = "EUR", DateTimeOffset? at = null, Guid? id = null, params Guid[] tags)
    {
        var date = at ?? Day1;
        var txId = id ?? Guid.CreateVersion7();
        _context.Add(new TransactionEntity
        {
            Id                   = txId,
            AccountId            = account,
            Type                 = type,
            Amount               = amount,
            ConvertedAmount      = amount,
            CurrencyCode         = accountCurrency,
            AccountCurrencyCode  = accountCurrency,
            ExchangeRate         = 1m,
            CategoryId           = category,
            CounterpartyId       = counterparty,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = type != "Income",
            CreatedAt            = date,
            UpdatedAt            = date,
            TransactionTags      = tags.Select(tag => new TransactionTagEntity { TransactionId = txId, TagId = tag }).ToList(),
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return txId;
    }

    private async Task<TransactionsOfRow> ByCategory(
        IEnumerable<Guid>? ids = null, bool includeNone = false, string type = "Expense", string currency = "EUR", int skip = 0, int take = 100,
        long? from = null, long? to = null, TransactionCategoryFilter? categories = null, IReadOnlyCollection<Guid>? accounts = null,
        TransactionTagFilter? tags = null, IReadOnlyCollection<string>? currencies = null)
    {
        var result = await _repository.FetchByCategoryRowAsync(
            type, currency, new TransactionCategoryFilter((ids ?? []).ToList(), includeNone), skip, take, from, to, categories, accounts, tags, currencies);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<TransactionsOfRow> ByCounterparty(
        Guid? counterparty, string type = "Expense", string currency = "EUR", int skip = 0, int take = 100,
        long? from = null, long? to = null, TransactionCategoryFilter? categories = null, IReadOnlyCollection<Guid>? accounts = null,
        TransactionTagFilter? tags = null, IReadOnlyCollection<string>? currencies = null)
    {
        var result = await _repository.FetchByCounterpartyRowAsync(type, currency, counterparty, skip, take, from, to, categories, accounts, tags, currencies);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    [Fact]
    public async Task ARowWithoutTransactions_IsEmpty()
    {
        var row = await ByCategory([_food]);

        Assert.Empty(row.Items);
        Assert.Equal(0, row.Count);
        Assert.Equal(0m, row.Total);
    }

    [Fact]
    public async Task ARowOfACategory_HoldsOnlyTheTransactionsOfThatCategory()
    {
        var inFood = Add(_eur1, 10m, _food);
        Add(_eur1, 20m, _cars);
        Add(_eur1, 30m);

        var row = await ByCategory([_food]);

        Assert.Equal(inFood, Assert.Single(row.Items).Id);
        Assert.Equal(1, row.Count);
        Assert.Equal(10m, row.Total);
    }

    [Fact]
    public async Task ACategoryDoesNotBringInItsSubcategories_UnlessTheyAreNamedToo()
    {
        Add(_eur1, 20m, _cars);
        Add(_eur1, 5m,  _fuel);

        Assert.Equal(20m, (await ByCategory([_cars])).Total);
        Assert.Equal(25m, (await ByCategory([_cars, _fuel])).Total);
    }

    [Fact]
    public async Task TheRowWithoutACategory_HoldsOnlyTheTransactionsWithoutOne()
    {
        var none = Add(_eur1, 7m);
        Add(_eur1, 10m, _food);

        var row = await ByCategory(includeNone: true);

        Assert.Equal(none, Assert.Single(row.Items).Id);
        Assert.Equal(7m, row.Total);
    }

    [Fact]
    public async Task OnlyTheAskedTypeCounts_NotTheOthers()
    {
        var expense = Add(_eur1, 10m, _food);
        Add(_eur1, 500m, _food, type: "Income");
        Add(_eur1, 200m, _food, type: "Transfer");
        Add(_eur1, 77m,  _food, type: "BalanceAdjustment");

        Assert.Equal(expense, Assert.Single((await ByCategory([_food])).Items).Id);
        Assert.Equal(500m, (await ByCategory([_food], type: "Income")).Total);
    }

    [Fact]
    public async Task OnlyTheCurrencyOfTheCardCounts_AndItsAmountIsTheOneInTheCurrencyOfTheAccount()
    {
        Add(_eur1, 10m, _food);
        // 40 EUR paid from the Swiss account, which took 38 CHF for it
        _context.Add(new TransactionEntity
        {
            Id = Guid.CreateVersion7(), AccountId = _chf, Type = "Expense", Amount = 40m, ConvertedAmount = 38m,
            CurrencyCode = "EUR", AccountCurrencyCode = "CHF", ExchangeRate = 1m, CategoryId = _food,
            TransactionDate = Day1, TransactionDateTicks = Day1.UtcTicks, IsDebit = true, CreatedAt = Day1, UpdatedAt = Day1,
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var swiss = await ByCategory([_food], currency: "CHF");

        Assert.Equal(38m, swiss.Total);
        Assert.Equal(1, swiss.Count);
        Assert.Equal(10m, (await ByCategory([_food])).Total);
    }

    [Fact]
    public async Task TheTransactionsComeNewestFirst_AndTheOnesOfTheSameMomentInTheOrderOfTheirIds()
    {
        var old  = Add(_eur1, 1m, _food, at: Day1.AddDays(-2));
        var new1 = Add(_eur1, 2m, _food, at: Day1, id: new Guid("00000000-0000-0000-0000-000000000002"));
        var new2 = Add(_eur1, 3m, _food, at: Day1, id: new Guid("00000000-0000-0000-0000-000000000001"));
        var mid  = Add(_eur1, 4m, _food, at: Day1.AddDays(-1));

        var row = await ByCategory([_food]);

        Assert.Equal([new2, new1, mid, old], row.Items.Select(t => t.Id));
    }

    [Fact]
    public async Task APageHoldsTheAskedTransactions_AndTheCountAndTheTotalAreThoseOfTheWholeRow()
    {
        var ids = Enumerable.Range(0, 5).Select(i => Add(_eur1, 10m + i, _food, at: Day1.AddDays(-i))).ToList();   // newest first: 0, 1, 2, 3, 4

        var first  = await ByCategory([_food], skip: 0, take: 2);
        var second = await ByCategory([_food], skip: 2, take: 2);
        var last   = await ByCategory([_food], skip: 4, take: 2);
        var beyond = await ByCategory([_food], skip: 5, take: 2);

        Assert.Equal(ids.Take(2),           first.Items.Select(t => t.Id));
        Assert.Equal(ids.Skip(2).Take(2),   second.Items.Select(t => t.Id));
        Assert.Equal(ids.Skip(4),           last.Items.Select(t => t.Id));
        Assert.Empty(beyond.Items);
        Assert.All(new[] { first, second, last, beyond }, page =>
        {
            Assert.Equal(5, page.Count);
            Assert.Equal(10m + 11m + 12m + 13m + 14m, page.Total);
        });
    }

    [Fact]
    public async Task ThePeriodCounts_TheFirstMomentIncluded_AndTheEndNot()
    {
        var before = Add(_eur1, 1m, _food, at: Day1.AddTicks(-1));
        var first  = Add(_eur1, 2m, _food, at: Day1);
        var last   = Add(_eur1, 4m, _food, at: Day1.AddDays(1).AddTicks(-1));
        var after  = Add(_eur1, 8m, _food, at: Day1.AddDays(1));

        var row = await ByCategory([_food], from: Day1.UtcTicks, to: Day1.AddDays(1).UtcTicks);

        Assert.Equal([last, first], row.Items.Select(t => t.Id));
        Assert.Equal(6m, row.Total);
        Assert.DoesNotContain(row.Items, t => t.Id == before || t.Id == after);
    }

    [Fact]
    public async Task TheFiltersOfTheReportCount_TheAccounts_TheTags_TheCategories_TheCurrencies()
    {
        var wanted = Add(_eur1, 1m, _food, _lidl, tags: [_tagA]);
        Add(_eur2, 2m, _food, _lidl, tags: [_tagA]);   // another account
        Add(_eur1, 4m, _food, _lidl, tags: [_tagB]);    // another tag
        Add(_eur1, 8m, _food, _lidl);                   // no tag

        var inAccount = await ByCategory([_food], accounts: [_eur1], tags: new TransactionTagFilter([_tagA], MatchAll: false));
        Assert.Equal(wanted, Assert.Single(inAccount.Items).Id);
        Assert.Equal(1m, inAccount.Total);

        var byCurrency = await ByCategory([_food], currencies: ["CHF"]);   // the filter and the card must both let it through
        Assert.Empty(byCurrency.Items);

        // the categories of the filter narrow the row, they never widen it
        var otherCategory = await ByCategory([_food], categories: new TransactionCategoryFilter([_cars], IncludeNone: false));
        Assert.Empty(otherCategory.Items);
    }

    [Fact]
    public async Task ATransactionWithSeveralTags_CountsOnce()
    {
        Add(_eur1, 5m, _food, tags: [_tagA, _tagB]);

        var row = await ByCategory([_food], tags: new TransactionTagFilter([_tagA, _tagB], MatchAll: false));

        Assert.Single(row.Items);
        Assert.Equal(1, row.Count);
        Assert.Equal(5m, row.Total);
    }

    [Fact]
    public async Task TheTransactionsAreReadWithTheirCurrencyAndTags()
    {
        Add(_eur1, 5m, _food, tags: [_tagA, _tagB]);

        var only = Assert.Single((await ByCategory([_food])).Items);

        Assert.Equal("EUR", only.Currency.Code);
        Assert.Equal(new[] { _tagA, _tagB }.Order(), only.TransactionTags.Select(l => l.TagId).Order());
    }

    [Fact]
    public async Task TheTotalOfARowIsTheAmountOfTheRowInTheReport()
    {
        Add(_eur1, 10m, _food);
        Add(_eur2, 20.5m, _food);
        Add(_eur1, 3m, _cars);
        Add(_eur1, 4m);

        var sums = (await _repository.FetchSumsByCategoryAsync("Expense")).Value!;

        foreach (var sum in sums.Where(s => s.CurrencyCode == "EUR"))
        {
            var row = sum.CategoryId is { } id ? await ByCategory([id]) : await ByCategory(includeNone: true);
            Assert.Equal(sum.Total, row.Total);
        }
    }

    [Fact]
    public async Task ARowOfACounterparty_HoldsOnlyTheTransactionsOfThatCounterparty()
    {
        var atLidl = Add(_eur1, 10m, _food, _lidl);
        Add(_eur1, 20m, _food, _shell);
        Add(_eur1, 30m, _food);

        var row = await ByCounterparty(_lidl);

        Assert.Equal(atLidl, Assert.Single(row.Items).Id);
        Assert.Equal(1, row.Count);
        Assert.Equal(10m, row.Total);
    }

    [Fact]
    public async Task TheRowWithoutACounterparty_HoldsOnlyTheTransactionsWithoutOne()
    {
        var none = Add(_eur1, 7m, _food);
        Add(_eur1, 10m, _food, _lidl);

        var row = await ByCounterparty(null);

        Assert.Equal(none, Assert.Single(row.Items).Id);
        Assert.Equal(7m, row.Total);
    }

    [Fact]
    public async Task ARowOfACounterparty_FollowsTheTypeTheCurrencyThePeriodThePagesAndTheFilters()
    {
        Add(_eur1, 500m, _food, _lidl, type: "Income");
        Add(_eur1, 1m, _food, _lidl, at: Day1.AddDays(-5));
        var newest = Add(_eur1, 2m, _food, _lidl, at: Day1);
        Add(_eur2, 4m, _food, _lidl);
        Add(_chf,  8m, _food, _lidl, accountCurrency: "CHF");

        var incomePage = await ByCounterparty(_lidl, type: "Income");
        var inPeriod   = await ByCounterparty(_lidl, from: Day1.AddDays(-1).UtcTicks, accounts: [_eur1]);
        var firstOnly  = await ByCounterparty(_lidl, skip: 0, take: 1);

        Assert.Equal(500m, incomePage.Total);
        Assert.Equal(newest, Assert.Single(inPeriod.Items).Id);
        Assert.Equal(2m, inPeriod.Total);
        Assert.Single(firstOnly.Items);
        Assert.Equal(3, firstOnly.Count);          // 1 + 2 + 4 of the EUR accounts
        Assert.Equal(7m, firstOnly.Total);
    }

    [Fact]
    public async Task TheTotalOfARowOfACounterpartyIsTheAmountOfTheRowInTheReport()
    {
        Add(_eur1, 10m, _food, _lidl);
        Add(_eur2, 20.5m, _cars, _lidl);
        Add(_eur1, 3m, _food, _shell);
        Add(_eur1, 4m);

        var sums = (await _repository.FetchSumsByCounterpartyAsync("Expense")).Value!;

        foreach (var sum in sums)
            Assert.Equal(sum.Total, (await ByCounterparty(sum.CounterpartyId)).Total);
    }
}
