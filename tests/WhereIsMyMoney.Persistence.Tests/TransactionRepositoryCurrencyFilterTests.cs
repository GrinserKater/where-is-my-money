using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// The filter by currencies of the reports (#111): a transaction counts when the currency of its account is among the chosen ones; it works for
/// every sum of the reports and together with the other filters.
/// </summary>
public class TransactionRepositoryCurrencyFilterTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _eur     = Guid.CreateVersion7();
    private readonly Guid _eurSav  = Guid.CreateVersion7();   // EUR, hidden
    private readonly Guid _chf     = Guid.CreateVersion7();
    private readonly Guid _pln     = Guid.CreateVersion7();   // PLN, archived
    private readonly Guid _food    = Guid.CreateVersion7();
    private readonly Guid _cars    = Guid.CreateVersion7();
    private readonly Guid _lidl    = Guid.CreateVersion7();
    private readonly Guid _holiday = Guid.CreateVersion7();

    private static readonly DateTimeOffset Jan = new(2026, 1, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Feb = new(2026, 2, 15, 12, 0, 0, TimeSpan.Zero);

    public TransactionRepositoryCurrencyFilterTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro",  Symbol = "€" },
            new CurrencyEntity     { Code = "CHF", Name = "Franc", Symbol = "CHF" },
            new CurrencyEntity     { Code = "PLN", Name = "Zloty", Symbol = "zł" },
            new CurrencyEntity     { Code = "USD", Name = "Dollar", Symbol = "$" },
            new AccountEntity      { Id = _eur,    Name = "Main",    CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _eurSav, Name = "Savings", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1, IsHidden = true },
            new AccountEntity      { Id = _chf,    Name = "Franc",   CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 2 },
            new AccountEntity      { Id = _pln,    Name = "Zloty",   CurrencyCode = "PLN", InitialBalance = 0m, SortOrder = 3, IsArchived = true },
            new CategoryEntity     { Id = _food, Name = "Food" },
            new CategoryEntity     { Id = _cars, Name = "Cars" },
            new CounterpartyEntity { Id = _lidl, Name = "Lidl", Kind = "Payee" },
            new TagEntity          { Id = _holiday, Name = "holiday" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private string CurrencyOf(Guid account) => account == _chf ? "CHF" : account == _pln ? "PLN" : "EUR";

    private void Add(
        decimal amount, Guid account, string type = "Expense", Guid? category = null, DateTimeOffset? at = null,
        string? transactionCurrency = null, params Guid[] tags)
    {
        var date = at ?? Jan;
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = account,
            Type                 = type,
            Amount               = amount,
            ConvertedAmount      = amount,
            CurrencyCode         = transactionCurrency ?? CurrencyOf(account),
            AccountCurrencyCode  = CurrencyOf(account),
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

    private async Task<IReadOnlyList<CategorySum>> ByCategory(
        IReadOnlyCollection<string>? currencies, string type = "Expense", long? from = null, long? to = null,
        TransactionCategoryFilter? categories = null, IReadOnlyCollection<Guid>? accounts = null, TransactionTagFilter? tags = null)
    {
        var result = await _repository.FetchSumsByCategoryAsync(type, from, to, categories, accounts, tags, currencies);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<decimal> ByCounterparty(IReadOnlyCollection<string>? currencies, string type = "Expense")
    {
        var result = await _repository.FetchSumsByCounterpartyAsync(type, null, null, null, null, null, currencies);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!.Sum(s => s.Total);
    }

    private async Task<TransactionDateRange?> Range(IReadOnlyCollection<string>? currencies, string type = "Expense")
    {
        var result = await _repository.FetchDateRangeAsync(type, null, null, null, currencies);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value;
    }

    /// <summary>1 EUR, 10 EUR (hidden account), 100 CHF, 1000 PLN (archived account).</summary>
    private void AddFour()
    {
        Add(1m,    _eur);
        Add(10m,   _eurSav);
        Add(100m,  _chf);
        Add(1000m, _pln);
    }

    // ── by category ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WithNoFilter_EveryCurrencyCounts()
    {
        AddFour();

        Assert.Equal(1111m, (await ByCategory(null)).Sum(s => s.Total));
    }

    [Fact]
    public async Task WithNoCurrencyChosen_EveryCurrencyCounts()
    {
        AddFour();

        Assert.Equal(1111m, (await ByCategory([])).Sum(s => s.Total));
    }

    [Fact]
    public async Task OnlyTheChosenCurrencyCounts_AccountsHiddenAndArchivedToo()
    {
        AddFour();

        Assert.Equal(11m,   (await ByCategory(["EUR"])).Sum(s => s.Total));    // both EUR accounts, the hidden one too
        Assert.Equal(100m,  (await ByCategory(["CHF"])).Sum(s => s.Total));
        Assert.Equal(1000m, (await ByCategory(["PLN"])).Sum(s => s.Total));    // an archived account
    }

    [Fact]
    public async Task SeveralChosenCurrenciesCountTogether_EachStillItsOwnSum()
    {
        AddFour();

        var sums = await ByCategory(["EUR", "CHF"]);

        Assert.Equal(111m, sums.Sum(s => s.Total));
        Assert.Equal(11m,  sums.Single(s => s.CurrencyCode == "EUR").Total);
        Assert.Equal(100m, sums.Single(s => s.CurrencyCode == "CHF").Total);
        Assert.DoesNotContain(sums, s => s.CurrencyCode == "PLN");
    }

    [Fact]
    public async Task ACurrencyThatNoAccountHas_CountsNothing()
    {
        AddFour();

        Assert.Empty(await ByCategory(["USD"]));
        Assert.Empty(await ByCategory(["XXX"]));
    }

    [Fact]
    public async Task ACurrencyChosenTwice_IsOneCurrency()
    {
        AddFour();

        Assert.Equal(11m, (await ByCategory(["EUR", "EUR"])).Sum(s => s.Total));
    }

    [Fact]
    public async Task TheCurrencyOfTheAccountDecides_NotTheCurrencyOfTheTransaction()
    {
        Add(5m, _eur, transactionCurrency: "USD");   // paid in dollars from a euro account: it is euros of the account

        Assert.Equal(5m, (await ByCategory(["EUR"])).Sum(s => s.Total));
        Assert.Empty(await ByCategory(["USD"]));
    }

    // ── together with the other filters ─────────────────────────────────────────────────

    [Fact]
    public async Task OnlyTheTypeThatIsAskedForCounts()
    {
        Add(1m,   _eur, "Expense");
        Add(10m,  _eur, "Income");
        Add(100m, _eur, "Transfer");

        Assert.Equal(1m,  (await ByCategory(["EUR"], "Expense")).Sum(s => s.Total));
        Assert.Equal(10m, (await ByCategory(["EUR"], "Income")).Sum(s => s.Total));
    }

    [Fact]
    public async Task TheFilterWorksTogetherWithThePeriod()
    {
        Add(1m,  _eur, at: Jan);
        Add(10m, _eur, at: Feb);
        Add(100m, _chf, at: Feb);
        var from = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks;

        Assert.Equal(10m, (await ByCategory(["EUR"], from: from)).Sum(s => s.Total));
    }

    [Fact]
    public async Task TheFilterWorksTogetherWithTheCategoriesTheAccountsAndTheTags()
    {
        Add(1m,    _eur,    category: _food, tags: [_holiday]);
        Add(10m,   _eur,    category: _cars, tags: [_holiday]);
        Add(100m,  _eurSav, category: _food, tags: [_holiday]);
        Add(1000m, _chf,    category: _food, tags: [_holiday]);
        Add(10000m, _eur,   category: _food);

        var food  = new TransactionCategoryFilter([_food], false);
        var tags  = new TransactionTagFilter([_holiday], MatchAll: false);

        Assert.Equal(101m, (await ByCategory(["EUR"], categories: food, tags: tags)).Sum(s => s.Total));
        Assert.Equal(1m,   (await ByCategory(["EUR"], categories: food, accounts: [_eur], tags: tags)).Sum(s => s.Total));
        // the account is in CHF and the currency is EUR: nothing is both
        Assert.Empty(await ByCategory(["EUR"], accounts: [_chf]));
    }

    // ── by counterparty and the dates ───────────────────────────────────────────────────

    [Fact]
    public async Task ByCounterparty_OnlyTheChosenCurrenciesCount()
    {
        AddFour();

        Assert.Equal(1111m, await ByCounterparty(null));
        Assert.Equal(1111m, await ByCounterparty([]));
        Assert.Equal(11m,   await ByCounterparty(["EUR"]));
        Assert.Equal(1100m, await ByCounterparty(["CHF", "PLN"]));
        Assert.Equal(0m,    await ByCounterparty(["USD"]));
    }

    [Fact]
    public async Task TheDates_AreThoseOfTheChosenCurrencies()
    {
        Add(1m, _eur, at: Jan);
        Add(1m, _chf, at: Feb);
        Add(1m, _pln, at: new DateTimeOffset(2030, 5, 5, 12, 0, 0, TimeSpan.Zero));

        var all  = await Range(null);
        var eur  = await Range(["EUR"]);
        var both = await Range(["EUR", "CHF"]);
        var none = await Range(["USD"]);

        Assert.Equal(new DateTimeOffset(2030, 5, 5, 12, 0, 0, TimeSpan.Zero).UtcTicks, all!.LastTicks);
        Assert.Equal((Jan.UtcTicks, Jan.UtcTicks), (eur!.FirstTicks, eur.LastTicks));
        Assert.Equal((Jan.UtcTicks, Feb.UtcTicks), (both!.FirstTicks, both.LastTicks));
        Assert.Null(none);
    }
}
