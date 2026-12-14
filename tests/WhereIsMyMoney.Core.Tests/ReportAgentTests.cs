using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>The report of spending by category (#84): rows per currency of the account, never converted, largest first.</summary>
public class ReportAgentTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;
    private readonly IReportAgent     _agent;

    private readonly Guid _eur = Guid.CreateVersion7();
    private readonly Guid _chf = Guid.CreateVersion7();
    private readonly Guid _pln = Guid.CreateVersion7();

    private readonly Guid _food   = Guid.CreateVersion7();
    private readonly Guid _cars   = Guid.CreateVersion7();
    private readonly Guid _fuel   = Guid.CreateVersion7();
    private readonly Guid _repair = Guid.CreateVersion7();
    private readonly Guid _a      = Guid.CreateVersion7();
    private readonly Guid _b      = Guid.CreateVersion7();
    private readonly Guid _c      = Guid.CreateVersion7();

    public ReportAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _agent = new ReportAgent(new TransactionRepository(_context), new CategoryRepository(_context));

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro",   Symbol = "€" },
            new CurrencyEntity { Code = "CHF", Name = "Franc",  Symbol = "Fr" },
            new CurrencyEntity { Code = "PLN", Name = "Zloty",  Symbol = "zł" },
            new AccountEntity  { Id = _eur, Name = "Main",  CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity  { Id = _chf, Name = "Swiss", CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 1 },
            new AccountEntity  { Id = _pln, Name = "Polish", CurrencyCode = "PLN", InitialBalance = 0m, SortOrder = 2 },
            new CategoryEntity { Id = _food,   Name = "Food" },
            new CategoryEntity { Id = _cars,   Name = "Cars" },
            new CategoryEntity { Id = _fuel,   Name = "Fuel",   ParentId = _cars },
            new CategoryEntity { Id = _repair, Name = "Repair", ParentId = _cars, IsArchived = true },
            new CategoryEntity { Id = _a, Name = "A" },
            new CategoryEntity { Id = _b, Name = "B", ParentId = _a },
            new CategoryEntity { Id = _c, Name = "C", ParentId = _b });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Spend(Guid account, string currency, decimal amount, Guid? category = null, string type = "Expense")
    {
        var date = DateTimeOffset.UtcNow;
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = account,
            Type                 = type,
            Amount               = amount,
            ConvertedAmount      = amount,
            CurrencyCode         = currency,
            AccountCurrencyCode  = currency,
            ExchangeRate         = 1m,
            CategoryId           = category,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = type != "Income",
            CreatedAt            = date,
            UpdatedAt            = date,
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private async Task<IReadOnlyList<CurrencySpending>> Report(bool group = false)
    {
        var result = await _agent.FetchSpendingByCategoryAsync(group);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<CurrencySpending> Eur(bool group = false) => (await Report(group)).Single(c => c.CurrencyCode == "EUR");

    private static string[] Names(CurrencySpending spending) => spending.Rows.Select(r => r.Name).ToArray();

    // ── what the report holds ────────────────────────────────────────────────────────────

    [Fact]
    public async Task ThereIsNothingToReport_WithoutExpenses()
    {
        Spend(_eur, "EUR", 500m, _food, type: "Income");

        Assert.Empty(await Report());
    }

    [Fact]
    public async Task TheRowsAreTheCategoriesWithTheirTotals_LargestFirst()
    {
        Spend(_eur, "EUR", 10m, _food);
        Spend(_eur, "EUR", 30m, _cars);
        Spend(_eur, "EUR", 20m, _food);

        var eur = await Eur();

        Assert.Equal(["Cars", "Food"], Names(eur));
        Assert.Equal([30m, 30m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal(60m, eur.Total);
    }

    [Fact]
    public async Task RowsWithTheSameAmountAreOrderedByName()
    {
        Spend(_eur, "EUR", 10m, _food);
        Spend(_eur, "EUR", 10m, _cars);
        Spend(_eur, "EUR", 10m, _a);

        Assert.Equal(["A", "Cars", "Food"], Names(await Eur()));
    }

    [Fact]
    public async Task EachRowHasItsShareOfTheTotal()
    {
        Spend(_eur, "EUR", 75m, _food);
        Spend(_eur, "EUR", 25m, _cars);

        var eur = await Eur();

        Assert.Equal([0.75m, 0.25m], eur.Rows.Select(r => r.Share).ToArray());
        Assert.Equal(1m, eur.Rows.Sum(r => r.Share));
    }

    [Fact]
    public async Task TheSharesAreExactFractions_NotRounded()
    {
        Spend(_eur, "EUR", 1m, _food);
        Spend(_eur, "EUR", 2m, _cars);

        var eur = await Eur();

        Assert.Equal(2m / 3m, eur.Rows[0].Share);
        Assert.Equal(1m / 3m, eur.Rows[1].Share);
    }

    [Fact]
    public async Task OnlyExpensesCount()
    {
        Spend(_eur, "EUR", 10m, _food);
        Spend(_eur, "EUR", 999m, _food, type: "Income");
        Spend(_eur, "EUR", 888m, _food, type: "Transfer");
        Spend(_eur, "EUR", 777m, _food, type: "BalanceAdjustment");

        var eur = await Eur();

        Assert.Equal(10m, eur.Total);
        Assert.Equal(10m, Assert.Single(eur.Rows).Amount);
    }

    [Fact]
    public async Task SpendingWithoutACategoryIsOneRowCalledNoCategory()
    {
        Spend(_eur, "EUR", 5m);
        Spend(_eur, "EUR", 7m);
        Spend(_eur, "EUR", 1m, _food);

        var eur = await Eur();

        var none = Assert.Single(eur.Rows, r => r.CategoryId is null);
        Assert.Equal("No category", none.Name);
        Assert.Equal(12m, none.Amount);
        Assert.Equal(["No category", "Food"], Names(eur));
    }

    [Fact]
    public async Task AnExpenseOfNothingIsNoRow_AndACurrencyWithoutRealSpendingIsNotListed()
    {
        Spend(_eur, "EUR", 0m, _food);
        Spend(_eur, "EUR", 10m, _cars);
        Spend(_chf, "CHF", 0m, _food);

        var report = await Report();

        var eur = Assert.Single(report);
        Assert.Equal("EUR", eur.CurrencyCode);
        Assert.Equal(["Cars"], Names(eur));
    }

    // ── currencies ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EachCurrencyHasItsOwnListAndTotal_WithoutConversion()
    {
        Spend(_eur, "EUR", 100m, _food);
        Spend(_chf, "CHF", 40m,  _food);
        Spend(_chf, "CHF", 10m,  _cars);

        var report = await Report();

        Assert.Equal(2, report.Count);
        var eur = report.Single(c => c.CurrencyCode == "EUR");
        var chf = report.Single(c => c.CurrencyCode == "CHF");
        Assert.Equal(100m, eur.Total);
        Assert.Equal(50m, chf.Total);
        Assert.Equal(["Food"], Names(eur));
        Assert.Equal(["Food", "Cars"], Names(chf));
        Assert.Equal(0.8m, chf.Rows[0].Share);
    }

    [Fact]
    public async Task TheCurrenciesAreOrderedByTheirTotals_LargestFirst_AndByCodeWhenTheyAreEqual()
    {
        Spend(_eur, "EUR", 50m, _food);
        Spend(_chf, "CHF", 300m, _food);
        Spend(_pln, "PLN", 50m, _food);

        var report = await Report();

        Assert.Equal(["CHF", "EUR", "PLN"], report.Select(c => c.CurrencyCode).ToArray());
    }

    // ── subcategories ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WithoutGrouping_ASubcategoryIsItsOwnRowNamedWithItsWholePath()
    {
        Spend(_eur, "EUR", 100m, _cars);
        Spend(_eur, "EUR", 30m,  _fuel);
        Spend(_eur, "EUR", 5m,   _repair);
        Spend(_eur, "EUR", 1m,   _c);

        var eur = await Eur(group: false);

        Assert.Equal(["Cars", "Cars → Fuel", "Cars → Repair", "A → B → C"], Names(eur));
        Assert.Equal([100m, 30m, 5m, 1m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal(136m, eur.Total);
    }

    [Fact]
    public async Task WithGrouping_ASubcategoryCountsInItsParentAtAnyDepth()
    {
        Spend(_eur, "EUR", 100m, _cars);
        Spend(_eur, "EUR", 30m,  _fuel);
        Spend(_eur, "EUR", 5m,   _repair);
        Spend(_eur, "EUR", 1m,   _c);
        Spend(_eur, "EUR", 2m,   _b);
        Spend(_eur, "EUR", 4m,   _food);

        var eur = await Eur(group: true);

        Assert.Equal(["Cars", "Food", "A"], Names(eur));
        Assert.Equal([135m, 4m, 3m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal(142m, eur.Total);
        Assert.Equal(_cars, eur.Rows[0].CategoryId);
    }

    [Fact]
    public async Task GroupingChangesNeitherTheTotalNorTheRowsWithoutACategory()
    {
        Spend(_eur, "EUR", 10m, _fuel);
        Spend(_eur, "EUR", 5m);

        var plain   = await Eur(group: false);
        var grouped = await Eur(group: true);

        Assert.Equal(plain.Total, grouped.Total);
        Assert.Equal(5m, grouped.Rows.Single(r => r.CategoryId is null).Amount);
        Assert.Equal(1m, grouped.Rows.Sum(r => r.Share));
    }

    [Fact]
    public async Task AnArchivedCategoryStaysInTheReportWithItsName()
    {
        Spend(_eur, "EUR", 5m, _repair);

        Assert.Equal(["Cars → Repair"], Names(await Eur(group: false)));
        Assert.Equal(["Cars"], Names(await Eur(group: true)));
    }

    [Fact]
    public async Task CategoriesThatAreEachOthersParentsDoNotHangTheReport()
    {
        var x = Guid.CreateVersion7();
        var y = Guid.CreateVersion7();
        _context.AddRange(new CategoryEntity { Id = x, Name = "X" }, new CategoryEntity { Id = y, Name = "Y" });
        _context.SaveChanges();
        _context.Set<CategoryEntity>().Single(c => c.Id == x).ParentId = y;
        _context.Set<CategoryEntity>().Single(c => c.Id == y).ParentId = x;
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        Spend(_eur, "EUR", 5m, x);
        Spend(_eur, "EUR", 7m, y);

        var plain   = await Eur(group: false).WaitAsync(TimeSpan.FromSeconds(10));
        var grouped = await Eur(group: true).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(12m, plain.Total);
        Assert.Equal(12m, grouped.Total);
        Assert.Equal(12m, grouped.Rows.Sum(r => r.Amount));
        Assert.Equal(["X → Y", "Y → X"], Names(plain));        // the walk up stops where it would come back to a category it has seen
        Assert.Equal(["X", "Y"], Names(grouped));
    }

    // ── failures ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ReturnsAFailure_WhenTheDatabaseFails()
    {
        _connection.Dispose();

        var result = await _agent.FetchSpendingByCategoryAsync(false);

        Assert.False(result.IsSuccess);
    }

    /// <summary>An agent whose repository for one of the two reads works on a database that is gone, the other one on the good one.</summary>
    private ReportAgent AgentWithABrokenRepository(bool brokenTransactions)
    {
        var gone = new SqliteConnection("Data Source=:memory:");
        gone.Open();
        var goneContext = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(gone).Options);
        gone.Dispose();
        return brokenTransactions
            ? new ReportAgent(new TransactionRepository(goneContext), new CategoryRepository(_context))
            : new ReportAgent(new TransactionRepository(_context), new CategoryRepository(goneContext));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReturnsAFailure_WhenEitherReadFails(bool transactionsFail)
    {
        Spend(_eur, "EUR", 10m, _food);

        var result = await AgentWithABrokenRepository(transactionsFail).FetchSpendingByCategoryAsync(false);

        Assert.False(result.IsSuccess);
    }
}
