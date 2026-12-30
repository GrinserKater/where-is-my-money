using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>
/// The transactions that make up one row of a report (#24): the list of a row counts what the row counts (the period, the filters, the currency
/// of the card), so its total is the amount of the row; with the subcategories grouped the subcategories belong to their category; a page holds
/// the asked transactions, newest first.
/// </summary>
public class ReportAgentRowTransactionsTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;
    private readonly IReportAgent     _agent;

    private readonly Guid _eur = Guid.CreateVersion7();
    private readonly Guid _eur2 = Guid.CreateVersion7();
    private readonly Guid _chf = Guid.CreateVersion7();

    private readonly Guid _food   = Guid.CreateVersion7();
    private readonly Guid _cars   = Guid.CreateVersion7();
    private readonly Guid _fuel   = Guid.CreateVersion7();
    private readonly Guid _repair = Guid.CreateVersion7();
    private readonly Guid _a      = Guid.CreateVersion7();
    private readonly Guid _b      = Guid.CreateVersion7();
    private readonly Guid _c      = Guid.CreateVersion7();

    private readonly Guid _lidl  = Guid.CreateVersion7();
    private readonly Guid _shell = Guid.CreateVersion7();
    private readonly Guid _acme  = Guid.CreateVersion7();
    private readonly Guid _tag   = Guid.CreateVersion7();

    public ReportAgentRowTransactionsTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _agent = new ReportAgent(
            new TransactionRepository(_context), new CategoryRepository(_context), new CounterpartyRepository(_context),
            new FixedTimeProvider(Noon, TimeZoneInfo.Utc));

        _context.AddRange(
            new CurrencyEntity     { Code = "EUR", Name = "Euro",  Symbol = "€" },
            new CurrencyEntity     { Code = "CHF", Name = "Franc", Symbol = "Fr" },
            new AccountEntity      { Id = _eur,  Name = "Main",  CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity      { Id = _eur2, Name = "Other", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1 },
            new AccountEntity      { Id = _chf,  Name = "Swiss", CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 2 },
            new CategoryEntity     { Id = _food,   Name = "Food" },
            new CategoryEntity     { Id = _cars,   Name = "Cars" },
            new CategoryEntity     { Id = _fuel,   Name = "Fuel",   ParentId = _cars },
            new CategoryEntity     { Id = _repair, Name = "Repair", ParentId = _cars, IsArchived = true },
            new CategoryEntity     { Id = _a, Name = "A" },
            new CategoryEntity     { Id = _b, Name = "B", ParentId = _a },
            new CategoryEntity     { Id = _c, Name = "C", ParentId = _b },
            new CounterpartyEntity { Id = _lidl,  Name = "Lidl",  Kind = "Payee" },
            new CounterpartyEntity { Id = _shell, Name = "Shell", Kind = "Payee" },
            new CounterpartyEntity { Id = _acme,  Name = "Acme",  Kind = "Payer" },
            new TagEntity          { Id = _tag, Name = "trip" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Guid Add(Guid account, string currency, decimal amount, Guid? category = null, Guid? counterparty = null, string type = "Expense",
        DateTimeOffset? at = null, bool tagged = false)
    {
        var date = at ?? Noon;
        var id   = Guid.CreateVersion7();
        _context.Add(new TransactionEntity
        {
            Id                   = id,
            AccountId            = account,
            Type                 = type,
            Amount               = amount,
            ConvertedAmount      = amount,
            CurrencyCode         = currency,
            AccountCurrencyCode  = currency,
            ExchangeRate         = 1m,
            CategoryId           = category,
            CounterpartyId       = counterparty,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = type != "Income",
            CreatedAt            = date,
            UpdatedAt            = date,
            TransactionTags      = tagged ? [new TransactionTagEntity { TransactionId = id, TagId = _tag }] : [],
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return id;
    }

    /// <summary>A set of transactions that has every kind of row: categories with subcategories, none, two currencies, two types, counterparties.</summary>
    private void Fill()
    {
        Add(_eur,  "EUR", 10m,   _food, _lidl);
        Add(_eur2, "EUR", 20.5m, _food, _lidl);
        Add(_eur,  "EUR", 30m,   _cars, _shell);
        Add(_eur,  "EUR", 4.25m, _fuel, _shell);
        Add(_eur,  "EUR", 6m,    _repair);
        Add(_eur,  "EUR", 1m,    _c, _lidl);
        Add(_eur,  "EUR", 2m,    _b);
        Add(_eur,  "EUR", 3m);
        Add(_chf,  "CHF", 7m,    _food, _shell);
        Add(_chf,  "CHF", 9m);
        Add(_eur,  "EUR", 500m,  _food, _acme, type: "Income");
        Add(_eur,  "EUR", 90m,   null,  _acme, type: "Income");
        Add(_eur,  "EUR", 77m,   _food, type: "Transfer");
    }

    private async Task<ReportRowTransactions> Category(
        Guid? id, string currency = "EUR", bool group = false, TransactionType type = TransactionType.Expense, ReportFilter? filter = null,
        int skip = 0, int take = 1000)
    {
        var result = await _agent.FetchCategoryRowTransactionsAsync(filter ?? ReportFilter.AllTime, type, currency, id, group, skip, take);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<ReportRowTransactions> Counterparty(
        Guid? id, string currency = "EUR", TransactionType type = TransactionType.Expense, ReportFilter? filter = null, int skip = 0, int take = 1000)
    {
        var result = await _agent.FetchCounterpartyRowTransactionsAsync(filter ?? ReportFilter.AllTime, type, currency, id, skip, take);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private static void AssertIsTheRow(FacetRow row, ReportRowTransactions list)
    {
        Assert.Equal(row.Amount, list.Total);
        Assert.Equal(row.Amount, list.Items.Sum(t => t.ConvertedAmount));
        Assert.Equal(list.Items.Count, list.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryRowOfTheDrainByCategory_IsMadeUpOfItsTransactions(bool group)
    {
        Fill();

        var report = (await _agent.FetchDrainByCategoryAsync(ReportFilter.AllTime, group)).Value!;

        Assert.Equal(2, report.Count);   // EUR and CHF
        foreach (var card in report)
            foreach (var row in card.Rows)
                AssertIsTheRow(row, await Category(row.Id, card.CurrencyCode, group));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EveryRowOfTheGainByCategory_IsMadeUpOfItsTransactions(bool group)
    {
        Fill();

        var report = (await _agent.FetchGainByCategoryAsync(ReportFilter.AllTime, group)).Value!;

        Assert.NotEmpty(report);
        foreach (var card in report)
            foreach (var row in card.Rows)
                AssertIsTheRow(row, await Category(row.Id, card.CurrencyCode, group, TransactionType.Income));
    }

    [Fact]
    public async Task EveryRowOfTheReportsByCounterparty_IsMadeUpOfItsTransactions()
    {
        Fill();

        foreach (var card in (await _agent.FetchDrainByCounterpartyAsync(ReportFilter.AllTime)).Value!)
            foreach (var row in card.Rows)
                AssertIsTheRow(row, await Counterparty(row.Id, card.CurrencyCode));

        foreach (var card in (await _agent.FetchGainByCounterpartyAsync(ReportFilter.AllTime)).Value!)
            foreach (var row in card.Rows)
                AssertIsTheRow(row, await Counterparty(row.Id, card.CurrencyCode, TransactionType.Income));
    }

    [Fact]
    public async Task ACategoryAloneHoldsItsOwnTransactions_NotThoseOfItsSubcategories()
    {
        Fill();

        var cars = await Category(_cars);

        Assert.Equal(30m, cars.Total);
        Assert.Equal(1, cars.Count);
    }

    [Fact]
    public async Task WithTheSubcategoriesGrouped_ACategoryHoldsThoseOfAllItsSubcategories_AtAnyDepth()
    {
        Fill();

        Assert.Equal(30m + 4.25m + 6m, (await Category(_cars, group: true)).Total);   // Cars, Fuel, Repair
        Assert.Equal(1m + 2m, (await Category(_a, group: true)).Total);               // B and C (A has none of its own)
        Assert.Equal(3, (await Category(_cars, group: true)).Count);
    }

    [Fact]
    public async Task TheRowWithoutACategory_HoldsTheTransactionsWithoutOne()
    {
        Fill();

        var none = await Category(null);

        Assert.Equal(3m, none.Total);
        Assert.Equal(1, none.Count);
        Assert.Equal(9m, (await Category(null, "CHF")).Total);
        Assert.Equal(90m, (await Category(null, type: TransactionType.Income)).Total);
    }

    [Fact]
    public async Task ACategoryThatDoesNotExist_HasNoTransactions_WhetherTheSubcategoriesAreGroupedOrNot()
    {
        Fill();
        var gone = Guid.CreateVersion7();

        Assert.Equal(0, (await Category(gone)).Count);
        Assert.Equal(0, (await Category(gone, group: true)).Count);
    }

    [Fact]
    public async Task TheRowWithoutACounterparty_HoldsTheTransactionsWithoutOne()
    {
        Fill();

        var none = await Counterparty(null);

        Assert.Equal(2m + 3m + 6m, none.Total);
        Assert.Equal(3, none.Count);
    }

    [Fact]
    public async Task OnlyTheTypeAndTheCurrencyOfTheCardCount()
    {
        Fill();

        var food = await Category(_food);

        Assert.Equal(10m + 20.5m, food.Total);                                           // no income, no transfer, no franc
        Assert.Equal(7m, (await Category(_food, "CHF")).Total);
        Assert.Equal(500m, (await Category(_food, type: TransactionType.Income)).Total);
    }

    [Fact]
    public async Task ThePeriodAndTheFiltersOfTheReportCount()
    {
        Fill();
        var inPeriod  = Add(_eur, "EUR", 100m, _food, at: Noon.AddDays(3));
        Add(_eur, "EUR", 200m, _food, at: Noon.AddDays(-30));
        var day       = DateOnly.FromDateTime(Noon.AddDays(3).DateTime);
        var onlyDay   = new ReportFilter(ReportPeriod.Custom(day, day));

        var byPeriod  = await Category(_food, filter: onlyDay);
        var byAccount = await Category(_food, filter: new ReportFilter(ReportPeriod.AllTime, CategoryFilter.None, new AccountFilter([_eur2])));
        var byTag     = await Category(_food, filter: new ReportFilter(ReportPeriod.AllTime, CategoryFilter.None, AccountFilter.None, new TagFilter([_tag])));

        Assert.Equal(inPeriod, Assert.Single(byPeriod.Items).Id);
        Assert.Equal(100m, byPeriod.Total);
        Assert.Equal(20.5m, byAccount.Total);
        Assert.Empty(byTag.Items);
    }

    [Fact]
    public async Task TheFiltersOfTheReportCount_ForARowOfACounterpartyToo()
    {
        Fill();
        var tagged = Add(_eur, "EUR", 11m, _food, _lidl, tagged: true);

        var byTag     = await Counterparty(_lidl, filter: new ReportFilter(ReportPeriod.AllTime, CategoryFilter.None, AccountFilter.None, new TagFilter([_tag])));
        var byAccount = await Counterparty(_lidl, filter: new ReportFilter(ReportPeriod.AllTime, CategoryFilter.None, new AccountFilter([_eur2])));

        Assert.Equal(tagged, Assert.Single(byTag.Items).Id);
        Assert.Equal(20.5m, byAccount.Total);
    }

    [Fact]
    public async Task APageHoldsTheAskedTransactionsNewestFirst_AndTheCountAndTheTotalAreThoseOfTheWholeRow()
    {
        var ids = Enumerable.Range(0, 5).Select(i => Add(_eur, "EUR", 10m + i, _food, at: Noon.AddDays(-i))).ToList();

        var first = await Category(_food, skip: 0, take: 2);
        var last  = await Category(_food, skip: 4, take: 2);

        Assert.Equal(ids.Take(2), first.Items.Select(t => t.Id));
        Assert.Equal(ids.Skip(4), last.Items.Select(t => t.Id));
        Assert.All(new[] { first, last }, page =>
        {
            Assert.Equal(5, page.Count);
            Assert.Equal(60m, page.Total);
        });
    }

    [Fact]
    public async Task TheTransactionsAreReadAsModels_WithTheirAccountCurrencyAndTags()
    {
        var id = Add(_chf, "CHF", 9m, _food, _lidl, tagged: true);

        var only = Assert.Single((await Category(_food, "CHF")).Items);

        Assert.Equal(id, only.Id);
        Assert.Equal(_chf, only.AccountId);
        Assert.Equal("CHF", only.Currency.Code);
        Assert.Equal(_lidl, only.CounterpartyId);
        Assert.Equal([_tag], only.TagIds);
        Assert.Equal(TransactionType.Expense, only.Type);
    }

    [Theory]
    [InlineData(-1, 10)]
    [InlineData(0, 0)]
    [InlineData(0, -5)]
    public async Task APageThatCannotBeRead_IsRefused(int skip, int take)
    {
        Assert.False((await _agent.FetchCategoryRowTransactionsAsync(ReportFilter.AllTime, TransactionType.Expense, "EUR", _food, false, skip, take)).IsSuccess);
        Assert.False((await _agent.FetchCounterpartyRowTransactionsAsync(ReportFilter.AllTime, TransactionType.Expense, "EUR", _lidl, skip, take)).IsSuccess);
    }
}
