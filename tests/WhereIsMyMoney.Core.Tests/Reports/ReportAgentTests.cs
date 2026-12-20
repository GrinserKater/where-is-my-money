using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The reports of drain by category (#84) and by counterparty (#85) and of gain by category (#93): rows per currency of the account, never converted, largest first.</summary>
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

    private readonly Guid _lidl  = Guid.CreateVersion7();
    private readonly Guid _shell = Guid.CreateVersion7();
    private readonly Guid _acme  = Guid.CreateVersion7();
    private readonly Guid _kauf1 = Guid.CreateVersion7();
    private readonly Guid _kauf2 = Guid.CreateVersion7();

    public ReportAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _agent = new ReportAgent(new TransactionRepository(_context), new CategoryRepository(_context), new CounterpartyRepository(_context), TimeProvider.System);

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
            new CategoryEntity { Id = _c, Name = "C", ParentId = _b },
            new CounterpartyEntity { Id = _lidl,  Name = "Lidl",     Kind = "Payee" },
            new CounterpartyEntity { Id = _shell, Name = "Shell",    Kind = "Payee", IsArchived = true },
            new CounterpartyEntity { Id = _acme,  Name = "Acme",     Kind = "Payer" },
            new CounterpartyEntity { Id = _kauf1, Name = "Kaufland", Kind = "Payee" },
            new CounterpartyEntity { Id = _kauf2, Name = "Kaufland", Kind = "Payee" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Spend(Guid account, string currency, decimal amount, Guid? category = null, string type = "Expense", Guid? counterparty = null)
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

    private async Task<IReadOnlyList<CurrencyFacet>> Report(bool group = false)
    {
        var result = await _agent.FetchDrainByCategoryAsync(ReportFilter.AllTime, group);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<CurrencyFacet> Eur(bool group = false) => (await Report(group)).Single(c => c.CurrencyCode == "EUR");

    private static string[] Names(CurrencyFacet spending) => spending.Rows.Select(r => r.Name).ToArray();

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

        var none = Assert.Single(eur.Rows, r => r.Id is null);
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
        Assert.Equal(_cars, eur.Rows[0].Id);
    }

    [Fact]
    public async Task GroupingChangesNeitherTheTotalNorTheRowsWithoutACategory()
    {
        Spend(_eur, "EUR", 10m, _fuel);
        Spend(_eur, "EUR", 5m);

        var plain   = await Eur(group: false);
        var grouped = await Eur(group: true);

        Assert.Equal(plain.Total, grouped.Total);
        Assert.Equal(5m, grouped.Rows.Single(r => r.Id is null).Amount);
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

        var result = await _agent.FetchDrainByCategoryAsync(ReportFilter.AllTime, false);

        Assert.False(result.IsSuccess);
    }

    /// <summary>A context on a database that is gone: every read through it fails.</summary>
    private static AppDbContext BrokenContext()
    {
        var gone = new SqliteConnection("Data Source=:memory:");
        gone.Open();
        var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(gone).Options);
        gone.Dispose();
        return context;
    }

    /// <summary>An agent whose repository for one of the reads works on a database that is gone, the others on the good one.</summary>
    private ReportAgent AgentWithABrokenRepository(bool brokenTransactions = false, bool brokenCategories = false, bool brokenCounterparties = false)
        => new(
            new TransactionRepository(brokenTransactions ? BrokenContext() : _context),
            new CategoryRepository(brokenCategories ? BrokenContext() : _context),
            new CounterpartyRepository(brokenCounterparties ? BrokenContext() : _context),
            TimeProvider.System);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReturnsAFailure_WhenEitherReadFails(bool transactionsFail)
    {
        Spend(_eur, "EUR", 10m, _food);

        var result = await AgentWithABrokenRepository(brokenTransactions: transactionsFail, brokenCategories: !transactionsFail)
            .FetchDrainByCategoryAsync(ReportFilter.AllTime, false);

        Assert.False(result.IsSuccess);
    }

    // ── by counterparty (#85) ────────────────────────────────────────────────────────────

    private async Task<IReadOnlyList<CurrencyFacet>> PlaceReport()
    {
        var result = await _agent.FetchDrainByCounterpartyAsync(ReportFilter.AllTime);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<CurrencyFacet> PlaceEur() => (await PlaceReport()).Single(c => c.CurrencyCode == "EUR");

    [Fact]
    public async Task ByPlace_ThereIsNothingToReport_WithoutExpenses()
    {
        Spend(_eur, "EUR", 500m, counterparty: _acme, type: "Income");

        Assert.Empty(await PlaceReport());
    }

    [Fact]
    public async Task ByPlace_TheRowsAreTheCounterpartiesWithTheirTotals_LargestFirst()
    {
        Spend(_eur, "EUR", 10m, counterparty: _lidl);
        Spend(_eur, "EUR", 50m, counterparty: _shell);
        Spend(_eur, "EUR", 20m, counterparty: _lidl);

        var eur = await PlaceEur();

        Assert.Equal(["Shell", "Lidl"], Names(eur));
        Assert.Equal([50m, 30m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal(80m, eur.Total);
        Assert.Equal(_shell, eur.Rows[0].Id);
        Assert.Equal(_lidl, eur.Rows[1].Id);
    }

    [Fact]
    public async Task ByPlace_RowsWithTheSameAmountAreOrderedByName()
    {
        Spend(_eur, "EUR", 10m, counterparty: _shell);
        Spend(_eur, "EUR", 10m, counterparty: _lidl);
        Spend(_eur, "EUR", 10m, counterparty: _acme);

        Assert.Equal(["Acme", "Lidl", "Shell"], Names(await PlaceEur()));
    }

    [Fact]
    public async Task ByPlace_EachRowHasItsExactShareOfTheTotal()
    {
        Spend(_eur, "EUR", 1m, counterparty: _lidl);
        Spend(_eur, "EUR", 2m, counterparty: _shell);

        var eur = await PlaceEur();

        Assert.Equal([2m / 3m, 1m / 3m], eur.Rows.Select(r => r.Share).ToArray());
    }

    [Fact]
    public async Task ByPlace_OnlyExpensesCount()
    {
        Spend(_eur, "EUR", 10m, counterparty: _lidl);
        Spend(_eur, "EUR", 999m, counterparty: _lidl, type: "Income");
        Spend(_eur, "EUR", 888m, counterparty: _lidl, type: "Transfer");
        Spend(_eur, "EUR", 777m, counterparty: _lidl, type: "BalanceAdjustment");

        var eur = await PlaceEur();

        Assert.Equal(10m, eur.Total);
        Assert.Equal(10m, Assert.Single(eur.Rows).Amount);
    }

    [Fact]
    public async Task ByPlace_SpendingWithoutACounterpartyIsOneRowCalledNoPayee()
    {
        Spend(_eur, "EUR", 5m);
        Spend(_eur, "EUR", 7m);
        Spend(_eur, "EUR", 1m, counterparty: _lidl);

        var eur = await PlaceEur();

        var none = Assert.Single(eur.Rows, r => r.Id is null);
        Assert.Equal("No payee", none.Name);
        Assert.Equal(12m, none.Amount);
        Assert.Equal(["No payee", "Lidl"], Names(eur));
    }

    [Fact]
    public async Task ByPlace_ACategoryDoesNotMatter_OnlyTheCounterpartyDoes()
    {
        Spend(_eur, "EUR", 5m, _food, counterparty: _lidl);
        Spend(_eur, "EUR", 7m, _cars, counterparty: _lidl);
        Spend(_eur, "EUR", 1m, _food);

        var eur = await PlaceEur();

        Assert.Equal(["Lidl", "No payee"], Names(eur));
        Assert.Equal(12m, eur.Rows[0].Amount);
    }

    [Fact]
    public async Task ByPlace_ACounterpartyThatIsGoneIsNoPayee()
    {
        var gone = Guid.CreateVersion7();
        _context.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF");
        Spend(_eur, "EUR", 5m, counterparty: gone);
        Spend(_eur, "EUR", 2m);

        var eur = await PlaceEur();

        var only = Assert.Single(eur.Rows);
        Assert.Null(only.Id);
        Assert.Equal("No payee", only.Name);
        Assert.Equal(7m, only.Amount);
    }

    [Fact]
    public async Task ByPlace_AnArchivedCounterpartyAndAPayerStayInTheReport()
    {
        Spend(_eur, "EUR", 5m, counterparty: _shell);   // archived
        Spend(_eur, "EUR", 4m, counterparty: _acme);    // a payer

        Assert.Equal(["Shell", "Acme"], Names(await PlaceEur()));
    }

    [Fact]
    public async Task ByPlace_CounterpartiesWithTheSameNameAreSeparateRows()
    {
        Spend(_eur, "EUR", 5m, counterparty: _kauf1);
        Spend(_eur, "EUR", 4m, counterparty: _kauf2);

        var eur = await PlaceEur();

        Assert.Equal(["Kaufland", "Kaufland"], Names(eur));
        Assert.Equal([5m, 4m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal([_kauf1, _kauf2], eur.Rows.Select(r => r.Id!.Value).ToArray());
    }

    [Fact]
    public async Task ByPlace_AnExpenseOfNothingIsNoRow_AndACurrencyWithoutRealSpendingIsNotListed()
    {
        Spend(_eur, "EUR", 0m, counterparty: _lidl);
        Spend(_eur, "EUR", 10m, counterparty: _shell);
        Spend(_chf, "CHF", 0m, counterparty: _lidl);

        var report = await PlaceReport();

        var eur = Assert.Single(report);
        Assert.Equal("EUR", eur.CurrencyCode);
        Assert.Equal(["Shell"], Names(eur));
    }

    [Fact]
    public async Task ByPlace_EachCurrencyHasItsOwnListAndTotal_LargestTotalFirst_WithoutConversion()
    {
        Spend(_eur, "EUR", 100m, counterparty: _lidl);
        Spend(_chf, "CHF", 400m, counterparty: _lidl);
        Spend(_chf, "CHF", 100m, counterparty: _shell);
        Spend(_pln, "PLN", 100m, counterparty: _lidl);

        var report = await PlaceReport();

        Assert.Equal(["CHF", "EUR", "PLN"], report.Select(c => c.CurrencyCode).ToArray());
        var chf = report[0];
        Assert.Equal(500m, chf.Total);
        Assert.Equal(["Lidl", "Shell"], Names(chf));
        Assert.Equal(0.8m, chf.Rows[0].Share);
        Assert.Equal(100m, report[1].Total);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ByPlace_ReturnsAFailure_WhenEitherReadFails(bool transactionsFail)
    {
        Spend(_eur, "EUR", 10m, counterparty: _lidl);

        var result = await AgentWithABrokenRepository(brokenTransactions: transactionsFail, brokenCounterparties: !transactionsFail)
            .FetchDrainByCounterpartyAsync(ReportFilter.AllTime);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task ByPlace_ReturnsAFailure_WhenTheDatabaseFails()
    {
        _connection.Dispose();

        var result = await _agent.FetchDrainByCounterpartyAsync(ReportFilter.AllTime);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task ByCategory_DoesNotReadTheCounterparties()
    {
        Spend(_eur, "EUR", 10m, _food);

        var result = await AgentWithABrokenRepository(brokenCounterparties: true).FetchDrainByCategoryAsync(ReportFilter.AllTime, false);

        Assert.True(result.IsSuccess);
    }

    // ── gain by category (#93) ───────────────────────────────────────────────────────────

    private async Task<IReadOnlyList<CurrencyFacet>> GainReport(bool group = false)
    {
        var result = await _agent.FetchGainByCategoryAsync(ReportFilter.AllTime, group);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<CurrencyFacet> GainEur(bool group = false) => (await GainReport(group)).Single(c => c.CurrencyCode == "EUR");

    [Fact]
    public async Task Gain_ThereIsNothingToReport_WithoutIncome()
    {
        Spend(_eur, "EUR", 500m, _food);

        Assert.Empty(await GainReport());
    }

    [Fact]
    public async Task Gain_TheRowsAreTheCategoriesWithTheirTotals_LargestFirst()
    {
        Spend(_eur, "EUR", 10m, _food, type: "Income");
        Spend(_eur, "EUR", 30m, _cars, type: "Income");
        Spend(_eur, "EUR", 20m, _food, type: "Income");

        var eur = await GainEur();

        Assert.Equal(["Cars", "Food"], Names(eur));
        Assert.Equal([30m, 30m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal(60m, eur.Total);
    }

    [Fact]
    public async Task Gain_EachRowHasItsExactShareOfTheTotal()
    {
        Spend(_eur, "EUR", 1m, _food, type: "Income");
        Spend(_eur, "EUR", 1m, _cars, type: "Income");
        Spend(_eur, "EUR", 2m, _a,    type: "Income");

        var eur = await GainEur();

        Assert.Equal([0.5m, 0.25m, 0.25m], eur.Rows.Select(r => r.Share).ToArray());
    }

    [Fact]
    public async Task Gain_OnlyIncomeCounts()
    {
        Spend(_eur, "EUR", 10m,  _food, type: "Income");
        Spend(_eur, "EUR", 999m, _food);
        Spend(_eur, "EUR", 888m, _food, type: "Transfer");
        Spend(_eur, "EUR", 777m, _food, type: "BalanceAdjustment");

        var eur = await GainEur();

        Assert.Equal(10m, eur.Total);
        Assert.Equal(10m, Assert.Single(eur.Rows).Amount);
    }

    [Fact]
    public async Task Gain_IncomeWithoutACategoryIsOneRowCalledNoCategory()
    {
        Spend(_eur, "EUR", 5m, type: "Income");
        Spend(_eur, "EUR", 7m, type: "Income");
        Spend(_eur, "EUR", 1m, _food, type: "Income");

        var eur = await GainEur();

        var none = Assert.Single(eur.Rows, r => r.Id is null);
        Assert.Equal("No category", none.Name);
        Assert.Equal(12m, none.Amount);
        Assert.Equal(["No category", "Food"], Names(eur));
    }

    [Fact]
    public async Task Gain_WithoutGrouping_ASubcategoryIsItsOwnRowNamedWithItsWholePath()
    {
        Spend(_eur, "EUR", 100m, _cars, type: "Income");
        Spend(_eur, "EUR", 30m,  _fuel, type: "Income");
        Spend(_eur, "EUR", 1m,   _c,    type: "Income");

        var eur = await GainEur(group: false);

        Assert.Equal(["Cars", "Cars → Fuel", "A → B → C"], Names(eur));
        Assert.Equal(131m, eur.Total);
    }

    [Fact]
    public async Task Gain_WithGrouping_ASubcategoryCountsInItsParentAtAnyDepth()
    {
        Spend(_eur, "EUR", 100m, _cars, type: "Income");
        Spend(_eur, "EUR", 30m,  _fuel, type: "Income");
        Spend(_eur, "EUR", 1m,   _c,    type: "Income");
        Spend(_eur, "EUR", 4m,   _food, type: "Income");

        var eur = await GainEur(group: true);

        Assert.Equal(["Cars", "Food", "A"], Names(eur));
        Assert.Equal([130m, 4m, 1m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal(135m, eur.Total);
    }

    [Fact]
    public async Task Gain_EachCurrencyHasItsOwnListAndTotal_LargestTotalFirst_WithoutConversion()
    {
        Spend(_eur, "EUR", 10m, _food, type: "Income");
        Spend(_chf, "CHF", 50m, _food, type: "Income");
        Spend(_pln, "PLN", 50m, _cars, type: "Income");

        var report = await GainReport();

        Assert.Equal(["CHF", "PLN", "EUR"], report.Select(c => c.CurrencyCode).ToArray());
        Assert.Equal([50m, 50m, 10m], report.Select(c => c.Total).ToArray());
    }

    [Fact]
    public async Task Gain_ReturnsAFailure_WhenTheDatabaseFails()
    {
        _connection.Dispose();

        var result = await _agent.FetchGainByCategoryAsync(ReportFilter.AllTime, false);

        Assert.False(result.IsSuccess);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Gain_ReturnsAFailure_WhenEitherReadFails(bool transactionsFail)
    {
        Spend(_eur, "EUR", 10m, _food, type: "Income");

        var result = await AgentWithABrokenRepository(brokenTransactions: transactionsFail, brokenCategories: !transactionsFail)
            .FetchGainByCategoryAsync(ReportFilter.AllTime, false);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task Gain_DoesNotReadTheCounterparties()
    {
        Spend(_eur, "EUR", 10m, _food, type: "Income");

        var result = await AgentWithABrokenRepository(brokenCounterparties: true).FetchGainByCategoryAsync(ReportFilter.AllTime, false);

        Assert.True(result.IsSuccess);
    }

    // ── Gain by counterparty (#94) ───────────────────────────────────────────────────────

    private async Task<IReadOnlyList<CurrencyFacet>> PayerReport()
    {
        var result = await _agent.FetchGainByCounterpartyAsync(ReportFilter.AllTime);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private async Task<CurrencyFacet> PayerEur() => (await PayerReport()).Single(c => c.CurrencyCode == "EUR");

    [Fact]
    public async Task ByPayer_ThereIsNothingToReport_WithoutIncome()
    {
        Spend(_eur, "EUR", 500m, counterparty: _lidl);

        Assert.Empty(await PayerReport());
    }

    [Fact]
    public async Task ByPayer_TheRowsAreTheCounterpartiesWithTheirTotals_LargestFirst()
    {
        Spend(_eur, "EUR", 10m, counterparty: _lidl, type: "Income");
        Spend(_eur, "EUR", 50m, counterparty: _acme, type: "Income");
        Spend(_eur, "EUR", 20m, counterparty: _lidl, type: "Income");

        var eur = await PayerEur();

        Assert.Equal(["Acme", "Lidl"], Names(eur));
        Assert.Equal([50m, 30m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal(80m, eur.Total);
        Assert.Equal(_acme, eur.Rows[0].Id);
        Assert.Equal(_lidl, eur.Rows[1].Id);
    }

    [Fact]
    public async Task ByPayer_RowsWithTheSameAmountAreOrderedByName()
    {
        Spend(_eur, "EUR", 10m, counterparty: _shell, type: "Income");
        Spend(_eur, "EUR", 10m, counterparty: _lidl, type: "Income");
        Spend(_eur, "EUR", 10m, counterparty: _acme, type: "Income");

        Assert.Equal(["Acme", "Lidl", "Shell"], Names(await PayerEur()));
    }

    [Fact]
    public async Task ByPayer_EachRowHasItsExactShareOfTheTotal()
    {
        Spend(_eur, "EUR", 1m, counterparty: _lidl, type: "Income");
        Spend(_eur, "EUR", 2m, counterparty: _acme, type: "Income");

        var eur = await PayerEur();

        Assert.Equal([2m / 3m, 1m / 3m], eur.Rows.Select(r => r.Share).ToArray());
    }

    [Fact]
    public async Task ByPayer_OnlyIncomeCounts()
    {
        Spend(_eur, "EUR", 10m, counterparty: _acme, type: "Income");
        Spend(_eur, "EUR", 999m, counterparty: _acme);
        Spend(_eur, "EUR", 888m, counterparty: _acme, type: "Transfer");
        Spend(_eur, "EUR", 777m, counterparty: _acme, type: "BalanceAdjustment");

        var eur = await PayerEur();

        Assert.Equal(10m, eur.Total);
        Assert.Equal(10m, Assert.Single(eur.Rows).Amount);
    }

    [Fact]
    public async Task ByPayer_IncomeWithoutACounterpartyIsOneRowCalledNoPayer()
    {
        Spend(_eur, "EUR", 5m, type: "Income");
        Spend(_eur, "EUR", 7m, type: "Income");
        Spend(_eur, "EUR", 1m, counterparty: _acme, type: "Income");

        var eur = await PayerEur();

        var none = Assert.Single(eur.Rows, r => r.Id is null);
        Assert.Equal("No payer", none.Name);
        Assert.Equal(12m, none.Amount);
        Assert.Equal(["No payer", "Acme"], Names(eur));
    }

    [Fact]
    public async Task ByPayer_ACategoryDoesNotMatter_OnlyTheCounterpartyDoes()
    {
        Spend(_eur, "EUR", 5m, _food, counterparty: _acme, type: "Income");
        Spend(_eur, "EUR", 7m, _cars, counterparty: _acme, type: "Income");
        Spend(_eur, "EUR", 1m, _food, type: "Income");

        var eur = await PayerEur();

        Assert.Equal(["Acme", "No payer"], Names(eur));
        Assert.Equal(12m, eur.Rows[0].Amount);
    }

    [Fact]
    public async Task ByPayer_ACounterpartyThatIsGoneIsNoPayer()
    {
        var gone = Guid.CreateVersion7();
        _context.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF");
        Spend(_eur, "EUR", 5m, counterparty: gone, type: "Income");
        Spend(_eur, "EUR", 2m, type: "Income");

        var eur = await PayerEur();

        var only = Assert.Single(eur.Rows);
        Assert.Null(only.Id);
        Assert.Equal("No payer", only.Name);
        Assert.Equal(7m, only.Amount);
    }

    [Fact]
    public async Task ByPayer_AnArchivedCounterpartyAndAPayeeStayInTheReport()
    {
        Spend(_eur, "EUR", 5m, counterparty: _shell, type: "Income");   // archived, and a payee
        Spend(_eur, "EUR", 4m, counterparty: _acme, type: "Income");

        Assert.Equal(["Shell", "Acme"], Names(await PayerEur()));
    }

    [Fact]
    public async Task ByPayer_CounterpartiesWithTheSameNameAreSeparateRows()
    {
        Spend(_eur, "EUR", 5m, counterparty: _kauf1, type: "Income");
        Spend(_eur, "EUR", 4m, counterparty: _kauf2, type: "Income");

        var eur = await PayerEur();

        Assert.Equal(["Kaufland", "Kaufland"], Names(eur));
        Assert.Equal([5m, 4m], eur.Rows.Select(r => r.Amount).ToArray());
        Assert.Equal([_kauf1, _kauf2], eur.Rows.Select(r => r.Id!.Value).ToArray());
    }

    [Fact]
    public async Task ByPayer_IncomeOfNothingIsNoRow_AndACurrencyWithoutRealIncomeIsNotListed()
    {
        Spend(_eur, "EUR", 0m, counterparty: _lidl, type: "Income");
        Spend(_eur, "EUR", 10m, counterparty: _acme, type: "Income");
        Spend(_chf, "CHF", 0m, counterparty: _lidl, type: "Income");

        var report = await PayerReport();

        var eur = Assert.Single(report);
        Assert.Equal("EUR", eur.CurrencyCode);
        Assert.Equal(["Acme"], Names(eur));
    }

    [Fact]
    public async Task ByPayer_EachCurrencyHasItsOwnListAndTotal_LargestTotalFirst_WithoutConversion()
    {
        Spend(_eur, "EUR", 100m, counterparty: _acme, type: "Income");
        Spend(_chf, "CHF", 400m, counterparty: _acme, type: "Income");
        Spend(_chf, "CHF", 100m, counterparty: _lidl, type: "Income");
        Spend(_pln, "PLN", 100m, counterparty: _acme, type: "Income");

        var report = await PayerReport();

        Assert.Equal(["CHF", "EUR", "PLN"], report.Select(c => c.CurrencyCode).ToArray());
        var chf = report[0];
        Assert.Equal(500m, chf.Total);
        Assert.Equal(["Acme", "Lidl"], Names(chf));
        Assert.Equal(0.8m, chf.Rows[0].Share);
        Assert.Equal(100m, report[1].Total);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ByPayer_ReturnsAFailure_WhenEitherReadFails(bool transactionsFail)
    {
        Spend(_eur, "EUR", 10m, counterparty: _acme, type: "Income");

        var result = await AgentWithABrokenRepository(brokenTransactions: transactionsFail, brokenCounterparties: !transactionsFail)
            .FetchGainByCounterpartyAsync(ReportFilter.AllTime);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task ByPayer_ReturnsAFailure_WhenTheDatabaseFails()
    {
        _connection.Dispose();

        var result = await _agent.FetchGainByCounterpartyAsync(ReportFilter.AllTime);

        Assert.False(result.IsSuccess);
    }

    [Fact]
    public async Task ByPayer_DoesNotReadTheCategories()
    {
        Spend(_eur, "EUR", 10m, _food, counterparty: _acme, type: "Income");

        var result = await AgentWithABrokenRepository(brokenCategories: true).FetchGainByCounterpartyAsync(ReportFilter.AllTime);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task ByPlace_AndByPayer_AreSeparateReports_TheSpendingIsNotInTheIncomeAndTheOtherWayRound()
    {
        Spend(_eur, "EUR", 10m, counterparty: _lidl);
        Spend(_eur, "EUR", 70m, counterparty: _lidl, type: "Income");

        Assert.Equal(10m, (await PlaceEur()).Total);
        Assert.Equal(70m, (await PayerEur()).Total);
    }
}
