using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// The filter by categories of the reports (#87): a transaction counts when its own category is among the chosen ones (a category chosen alone
/// does not bring in its subcategories), the transactions without a category count when that is asked for, and it works for every sum of the reports.
/// </summary>
public class TransactionRepositoryCategoryFilterTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _eur   = Guid.CreateVersion7();
    private readonly Guid _food  = Guid.CreateVersion7();
    private readonly Guid _cars  = Guid.CreateVersion7();
    private readonly Guid _fuel  = Guid.CreateVersion7();
    private readonly Guid _old   = Guid.CreateVersion7();
    private readonly Guid _lidl  = Guid.CreateVersion7();
    private readonly Guid _shell = Guid.CreateVersion7();

    private static readonly DateTimeOffset Jan = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);

    public TransactionRepositoryCategoryFilterTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity      { Id = _eur, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new CategoryEntity     { Id = _food, Name = "Food" },
            new CategoryEntity     { Id = _cars, Name = "Cars" },
            new CategoryEntity     { Id = _fuel, Name = "Fuel", ParentId = _cars },
            new CategoryEntity     { Id = _old,  Name = "Old",  IsArchived = true },
            new CounterpartyEntity { Id = _lidl,  Name = "Lidl",  Kind = "Payee" },
            new CounterpartyEntity { Id = _shell, Name = "Shell", Kind = "Payee" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Add(decimal amount, Guid? category, string type = "Expense", Guid? counterparty = null, DateTimeOffset? at = null)
    {
        var date = at ?? Jan;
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
            CounterpartyId       = counterparty,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = type != "Income",
            CreatedAt            = date,
            UpdatedAt            = date,
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private static TransactionCategoryFilter Only(params Guid[] ids) => new(ids, false);

    private static TransactionCategoryFilter WithNone(params Guid[] ids) => new(ids, true);

    private async Task<decimal> ByCategory(TransactionCategoryFilter? filter, string type = "Expense", long? from = null, long? to = null)
    {
        var result = await _repository.FetchSumsByCategoryAsync(type, from, to, filter);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Sum(s => s.Total);
    }

    private async Task<decimal> ByCounterparty(TransactionCategoryFilter? filter, string type = "Expense")
    {
        var result = await _repository.FetchSumsByCounterpartyAsync(type, null, null, filter);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Sum(s => s.Total);
    }

    private async Task<TransactionDateRange?> Range(TransactionCategoryFilter? filter, string type = "Expense")
    {
        var result = await _repository.FetchDateRangeAsync(type, filter);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    private void AddThree()
    {
        Add(1m,   _food);
        Add(10m,  _cars);
        Add(100m, _fuel);
        Add(1000m, null);
    }

    // ── what counts ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WithoutAFilter_EveryCategoryCounts_AndSoDoTheTransactionsWithoutOne()
    {
        AddThree();

        Assert.Equal(1111m, await ByCategory(null));
        Assert.Equal(1111m, await ByCounterparty(null));
    }

    [Fact]
    public async Task AFilterWithNothingChosen_IsNoFilter()
    {
        AddThree();

        Assert.Equal(1111m, await ByCategory(Only()));
        Assert.Equal(1111m, await ByCounterparty(Only()));
        Assert.NotNull(await Range(Only()));
    }

    [Fact]
    public async Task AChosenCategoryCountsOnlyItsOwnTransactions_NotThoseOfItsSubcategories()
    {
        AddThree();

        Assert.Equal(10m,  await ByCategory(Only(_cars)));
        Assert.Equal(100m, await ByCategory(Only(_fuel)));
        Assert.Equal(10m,  await ByCounterparty(Only(_cars)));
    }

    [Fact]
    public async Task SeveralChosenCategoriesCountTogether()
    {
        AddThree();

        Assert.Equal(110m, await ByCategory(Only(_cars, _fuel)));
        Assert.Equal(101m, await ByCategory(Only(_food, _fuel)));
        Assert.Equal(110m, await ByCounterparty(Only(_cars, _fuel)));
    }

    [Fact]
    public async Task NoCategoryCountsTheTransactionsWithoutOne_AloneOrWithTheChosenCategories()
    {
        AddThree();

        Assert.Equal(1000m, await ByCategory(WithNone()));
        Assert.Equal(1001m, await ByCategory(WithNone(_food)));
        Assert.Equal(1000m, await ByCounterparty(WithNone()));
        Assert.Equal(1100m, await ByCounterparty(WithNone(_fuel)));
    }

    [Fact]
    public async Task AnArchivedCategoryCountsLikeAnyOther()
    {
        Add(7m, _old);
        Add(1m, _food);

        Assert.Equal(7m, await ByCategory(Only(_old)));
    }

    [Fact]
    public async Task ACategoryThatIsNotThere_CountsNothing()
    {
        AddThree();

        Assert.Equal(0m, await ByCategory(Only(Guid.CreateVersion7())));
        Assert.Equal(0m, await ByCounterparty(Only(Guid.CreateVersion7())));
        Assert.Null(await Range(Only(Guid.CreateVersion7())));
    }

    [Fact]
    public async Task ManyChosenCategoriesAreNoProblem()
    {
        AddThree();
        var many = Enumerable.Range(0, 2000).Select(_ => Guid.CreateVersion7()).Append(_cars).ToArray();

        Assert.Equal(10m, await ByCategory(Only(many)));
    }

    // ── together with the rest ───────────────────────────────────────────────────────────

    [Fact]
    public async Task TheFilterWorksTogetherWithTheTypeAndThePeriod()
    {
        var feb = Jan.AddMonths(1);
        Add(1m,   _food);                                         // in the period, the category
        Add(10m,  _food, at: feb);                                // the category, out of the period
        Add(100m, _cars);                                         // in the period, another category
        Add(1000m, _food, type: "Income");                        // another type
        Add(10000m, _food, type: "Transfer");

        var jan1 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;
        var feb1 = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

        Assert.Equal(1m,    await ByCategory(Only(_food), "Expense", jan1, feb1));
        Assert.Equal(1000m, await ByCategory(Only(_food), "Income", jan1, feb1));
    }

    [Fact]
    public async Task TheSumsOfACounterpartyCountOnlyTheTransactionsOfTheChosenCategories()
    {
        Add(5m,  _food, counterparty: _lidl);
        Add(50m, _cars, counterparty: _lidl);
        Add(7m,  _food, counterparty: _shell);

        var result = await _repository.FetchSumsByCounterpartyAsync("Expense", null, null, Only(_food));

        Assert.Equal(5m, result.Value!.Single(s => s.CounterpartyId == _lidl).Total);
        Assert.Equal(7m, result.Value!.Single(s => s.CounterpartyId == _shell).Total);
    }

    [Fact]
    public async Task TheSumsByCategoryAreOneRowPerChosenCategory()
    {
        AddThree();

        var result = await _repository.FetchSumsByCategoryAsync("Expense", null, null, Only(_food, _fuel));

        Assert.Equal(2, result.Value!.Count);
        Assert.Equal(1m,   result.Value.Single(s => s.CategoryId == _food).Total);
        Assert.Equal(100m, result.Value.Single(s => s.CategoryId == _fuel).Total);
    }

    // ── the dates of the first and the last transaction ──────────────────────────────────

    [Fact]
    public async Task TheDatesAreThoseOfTheTransactionsOfTheChosenCategoriesOnly()
    {
        Add(1m, _food, at: new DateTimeOffset(2010, 1, 1, 12, 0, 0, TimeSpan.Zero));   // another category: earlier
        Add(1m, _cars, at: new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.Zero));
        Add(1m, _cars, at: new DateTimeOffset(2021, 1, 1, 12, 0, 0, TimeSpan.Zero));
        Add(1m, _food, at: new DateTimeOffset(2035, 1, 1, 12, 0, 0, TimeSpan.Zero));   // another category: later

        var range = await Range(Only(_cars));

        Assert.Equal(new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.Zero).UtcTicks, range!.FirstTicks);
        Assert.Equal(new DateTimeOffset(2021, 1, 1, 12, 0, 0, TimeSpan.Zero).UtcTicks, range.LastTicks);
    }

    [Fact]
    public async Task TheDatesIncludeTheTransactionsWithoutACategory_WhenNoCategoryIsChosen()
    {
        Add(1m, null,  at: new DateTimeOffset(2012, 1, 1, 12, 0, 0, TimeSpan.Zero));
        Add(1m, _cars, at: new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.Zero));
        Add(1m, _food, at: new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero));

        var range = await Range(WithNone(_cars));

        Assert.Equal(new DateTimeOffset(2012, 1, 1, 12, 0, 0, TimeSpan.Zero).UtcTicks, range!.FirstTicks);
        Assert.Equal(new DateTimeOffset(2020, 1, 1, 12, 0, 0, TimeSpan.Zero).UtcTicks, range.LastTicks);
    }

    [Fact]
    public async Task AFilterIsNotAppliedBeyondTheTypeOfTheDates()
    {
        Add(1m, _cars, type: "Income");

        Assert.Null(await Range(Only(_cars), "Expense"));
        Assert.NotNull(await Range(Only(_cars), "Income"));
    }

    [Fact]
    public async Task ReturnsAFailure_WhenTheDatabaseFails()
    {
        _connection.Dispose();

        Assert.False((await _repository.FetchSumsByCategoryAsync("Expense", null, null, Only(_cars))).IsSuccess);
        Assert.False((await _repository.FetchSumsByCounterpartyAsync("Expense", null, null, Only(_cars))).IsSuccess);
        Assert.False((await _repository.FetchDateRangeAsync("Expense", Only(_cars))).IsSuccess);
    }
}
