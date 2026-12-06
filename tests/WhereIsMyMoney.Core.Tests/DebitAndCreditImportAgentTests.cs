using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhereIsMyMoney.Core;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Persistence.Tests;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>A clock that stands still; its local time zone is Zurich, one hour ahead of UTC in December.</summary>
public sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");
}

/// <summary>
/// Reading Debit&amp;Credit and importing from it with the real agents on real databases (WIMM in memory, Debit&amp;Credit a synthetic
/// file in its format): what is stored, what the summary says, the log, and importing the same data again.
/// </summary>
public class DebitAndCreditImportAgentTests : IDisposable
{
    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");
    private static readonly DateTimeOffset Now  = new(2026, 12, 4, 10, 15, 30, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;
    private readonly DebitAndCreditTestDatabase _dc = new();
    private readonly string _root = Directory.CreateTempSubdirectory("wimm-dc-agent-").FullName;
    private readonly string _logFolder;
    private readonly string _home;

    private readonly ITransactionAgent           _transactions;
    private readonly IAccountAgent               _accounts;
    private readonly IDebitAndCreditImportAgent  _agent;

    private readonly Guid _oldAccountId = Guid.CreateVersion7();
    private readonly Guid _archivedCategoryId = Guid.CreateVersion7();

    public DebitAndCreditImportAgentTests()
    {
        _logFolder = Path.Combine(_root, "import-logs");
        _home      = Path.Combine(_root, "home");

        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _transactions = new TransactionAgent(new TransactionRepository(_context));
        _accounts     = new AccountAgent(new AccountRepository(_context));
        var time      = new FixedTime(Now);
        _agent = new DebitAndCreditImportAgent(
            new DebitAndCreditLocator(_home), new DebitAndCreditReader(), new TransactionImportRepository(_context), _accounts,
            new CurrencyAgent(new CurrencyRepository(_context)),
            new CategoryAgent(new CategoryRepository(_context), _transactions),
            new CounterpartyAgent(new CounterpartyRepository(_context), _transactions),
            new TagAgent(new TagRepository(_context), _transactions),
            new DebitAndCreditImportLog(_logFolder, time), time);

        _context.AddRange(
            new CurrencyEntity { Code = "CHF", Name = "Franc", Symbol = "Fr" },
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = _oldAccountId, Name = "Old", CurrencyCode = "CHF", SortOrder = 0 },
            new CategoryEntity { Id = _archivedCategoryId, Name = "Old category", IsArchived = true });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _dc.Dispose();
        _context.Dispose();
        _connection.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // ── The data of Debit&Credit used by the tests ───────────────────────────────────────

    private static double At(int day, int hour = 9, int minute = 30, int second = 45) =>
        DebitAndCreditTestDatabase.Seconds(new DateTimeOffset(2026, 3, day, hour, minute, second, TimeSpan.Zero));

    /// <summary>
    /// "Main" (CHF) and "Savings" (EUR, hidden). An expense, an income, a transfer of 40 CHF that arrives as 38 EUR, a correction
    /// of the balance of Savings, and (with <paramref name="withProblem"/>) a transaction of an amount of 0 that is left out.
    /// Balances: Main 34.50, Savings 28.00.
    /// </summary>
    private void Seed(bool withProblem = true)
    {
        var main    = _dc.AddAccount("Main", "CHF", uuid: "acc-main");
        var savings = _dc.AddAccount("Savings", "EUR", hidden: true, uuid: "acc-sav");
        var food    = _dc.AddCategory("Food");
        var cars    = _dc.AddCategory("Cars");
        var fuel    = _dc.AddCategory("Fuel", cars);
        var balance = _dc.AddCategory("Balancing transaction");

        _dc.AddTransaction(main, 0, -25.5, At(14), category: food, description: _dc.AddDescription("Milk"), payee: _dc.AddPayee("Shop"),
            tag: _dc.AddTag("home"), uuid: "e1");
        _dc.AddTransaction(main, 1, 100L, At(15), category: fuel, payee: _dc.AddPayee("Employer"), uuid: "i1");
        var outLeg = _dc.AddTransaction(main, 2, -40L, At(16), uuid: "out");
        var inLeg  = _dc.AddTransaction(savings, 2, 38L, At(16), uuid: "in");
        _dc.Link(outLeg, inLeg);
        _dc.AddTransaction(savings, 0, -10L, At(17), category: balance, uuid: "adj");
        if (withProblem)
            _dc.AddTransaction(main, 0, 0L, At(18), uuid: "zero");
    }

    private async Task<DebitAndCreditSource> Read()
    {
        var result = await _agent.ReadAsync(_dc.Path);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private static DebitAndCreditImportRequest Everything(DebitAndCreditSource source) =>
        new() { Accounts = source.DefaultChoices, TimeZone = Zurich };

    private async Task<DebitAndCreditImportSummary> ImportEverything()
    {
        var source = await Read();
        var result = await _agent.ImportAsync(source, Everything(source));
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private (int Accounts, int Transactions) Counts()
    {
        _context.ChangeTracker.Clear();
        return (_context.Accounts.Count(), _context.Transactions.Count());
    }

    private TransactionEntity Stored(string externalId)
    {
        _context.ChangeTracker.Clear();
        return _context.Transactions.AsNoTracking().Single(t => t.ExternalSource == ExternalSources.DebitAndCredit && t.ExternalId == externalId);
    }

    private AccountEntity StoredAccount(string externalId)
    {
        _context.ChangeTracker.Clear();
        return _context.Accounts.AsNoTracking().Single(a => a.ExternalSource == ExternalSources.DebitAndCredit && a.ExternalId == externalId);
    }

    // ── Reading ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Read_ReturnsTheDataOfDebitAndCredit_AndWhatExistsInWimm()
    {
        Seed();
        _context.AddRange(
            new CounterpartyEntity { Id = Guid.CreateVersion7(), Name = "Existing payee", Kind = "Payee" },
            new TagEntity { Id = Guid.CreateVersion7(), Name = "existing tag" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var source = await Read();

        Assert.Equal(["Existing payee"], source.Context.Counterparties.Select(c => c.Name));
        Assert.Equal(["existing tag"], source.Context.Tags.Select(t => t.Name));
        Assert.Equal(_dc.Path, source.Path);
        Assert.Equal(["Main", "Savings"], source.Data.Accounts.Select(a => a.Name));
        Assert.Equal(6, source.Data.Transactions.Count);
        Assert.Equal(["Old"], source.Context.Accounts.Select(a => a.Name));
        Assert.Equal(["CHF", "EUR"], source.Context.Currencies.Select(c => c.Code).Order());
        Assert.Equal(["Old category"], source.Context.Categories.Select(c => c.Name));
        Assert.Empty(source.Context.ImportedTransactionIds);
    }

    [Fact]
    public async Task Read_WithoutAPath_FindsTheLiveDatabase()
    {
        Seed();
        _dc.CloseWriter();
        var locator = new DebitAndCreditLocator(_home);
        Directory.CreateDirectory(Path.GetDirectoryName(locator.DatabasePath)!);
        File.Copy(_dc.Path, locator.DatabasePath);

        var result = await _agent.ReadAsync();

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(locator.DatabasePath, result.Value!.Path);
        Assert.Equal(2, result.Value.Data.Accounts.Count);
    }

    [Fact]
    public async Task Read_WithoutAPath_ReportsADatabaseThatIsNotThere()
    {
        var result = await _agent.ReadAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(DebitAndCreditSourceError.NotFound, Assert.IsType<DebitAndCreditSourceException>(result.Error).Kind);
        Assert.Contains(new DebitAndCreditLocator(_home).DatabasePath, result.Error!.Message);   // it says where it looked
    }

    [Fact]
    public async Task Read_ReportsAFileThatCannotBeUsed_WithTheKindOfTheProblem()
    {
        var notDatabase = Path.Combine(_root, "text.sqlite");
        File.WriteAllText(notDatabase, new string('x', 500));
        var empty = Path.Combine(_root, "empty.sqlite");
        File.WriteAllBytes(empty, []);

        var damaged = await _agent.ReadAsync(notDatabase);
        var unknown = await _agent.ReadAsync(empty);
        var missing = await _agent.ReadAsync(Path.Combine(_root, "missing.sqlite"));

        Assert.Equal(DebitAndCreditSourceError.Damaged, Assert.IsType<DebitAndCreditSourceException>(damaged.Error).Kind);
        Assert.Equal(DebitAndCreditSourceError.UnknownSchema, Assert.IsType<DebitAndCreditSourceException>(unknown.Error).Kind);
        Assert.Equal(DebitAndCreditSourceError.NotFound, Assert.IsType<DebitAndCreditSourceException>(missing.Error).Kind);
    }

    private sealed class FailingCurrencies : ICurrencyAgent
    {
        public Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync() =>
            Task.FromResult(Result<IReadOnlyList<Currency>>.Failure(new InvalidOperationException("no currencies")));
    }

    [Fact]
    public async Task Read_Fails_WhenTheCurrenciesCannotBeRead()
    {
        Seed();
        var time = new FixedTime(Now);
        var agent = new DebitAndCreditImportAgent(
            new DebitAndCreditLocator(_home), new DebitAndCreditReader(), new TransactionImportRepository(_context), _accounts,
            new FailingCurrencies(),
            new CategoryAgent(new CategoryRepository(_context), _transactions),
            new CounterpartyAgent(new CounterpartyRepository(_context), _transactions),
            new TagAgent(new TagRepository(_context), _transactions),
            new DebitAndCreditImportLog(_logFolder, time), time);

        var result = await agent.ReadAsync(_dc.Path);

        Assert.False(result.IsSuccess);
        Assert.Equal("no currencies", result.Error!.Message);
    }

    [Theory]
    [InlineData("Accounts")]
    [InlineData("Currencies")]
    [InlineData("Categories")]
    [InlineData("Counterparties")]
    [InlineData("Tags")]
    [InlineData("Transactions")]
    public async Task Read_Fails_WhenWhatExistsInWimmCannotBeRead(string table)
    {
        Seed();
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = $"PRAGMA foreign_keys = OFF; DROP TABLE {table}";
            command.ExecuteNonQuery();
        }

        var result = await _agent.ReadAsync(_dc.Path);

        Assert.False(result.IsSuccess);
        Assert.IsNotType<DebitAndCreditSourceException>(result.Error);
    }

    [Fact]
    public async Task Read_ReportsAFileThatCannotBeOpened_AsUnreadable()
    {
        if (OperatingSystem.IsWindows()) return;   // the permissions of a file are set and checked differently there; Debit&Credit is a macOS application

        Seed();
        _dc.CloseWriter();
        var locked = Path.Combine(_root, "locked.sqlite");
        File.Copy(_dc.Path, locked);
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            var result = await _agent.ReadAsync(locked);

            Assert.False(result.IsSuccess);
            Assert.Equal(DebitAndCreditSourceError.Unreadable, Assert.IsType<DebitAndCreditSourceException>(result.Error).Kind);
        }
        finally { File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
    }

    [Fact]
    public async Task Read_ReadsABackupFileLikeTheLiveDatabase()
    {
        Seed();
        _dc.CloseWriter();
        var backup = Path.Combine(_root, "2026-03-20.dcbackup");
        File.Copy(_dc.Path, backup);

        var result = await _agent.ReadAsync(backup);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(backup, result.Value!.Path);
    }

    [Fact]
    public async Task Read_SuggestsTheAccountOfTheSameNameAndCurrency_AndTheOneImportedBefore()
    {
        Seed();
        var sameName = Guid.CreateVersion7();
        var imported = Guid.CreateVersion7();
        _context.AddRange(
            new AccountEntity { Id = sameName, Name = "  main ", CurrencyCode = "CHF", SortOrder = 1 },
            new AccountEntity { Id = imported, Name = "Renamed later", CurrencyCode = "EUR", SortOrder = 2,
                                ExternalSource = ExternalSources.DebitAndCredit, ExternalId = "acc-sav" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var source = await Read();

        Assert.Equal(sameName, source.DefaultChoices["acc-main"].ExistingAccountId);
        Assert.Equal(imported, source.DefaultChoices["acc-sav"].ExistingAccountId);
    }

    [Fact]
    public async Task Read_SuggestsANewAccount_WhenNothingFits()
    {
        Seed();

        var source = await Read();

        Assert.All(source.DefaultChoices.Values, c => Assert.True(c.IsNew));
        Assert.Equal(2, source.DefaultChoices.Count);
    }

    [Fact]
    public async Task Read_AndImport_NeverChangeTheFilesOfDebitAndCredit()
    {
        Seed();   // the writer of the synthetic database stays open, as Debit&Credit does while it runs
        var before = _dc.Fingerprint();
        var names  = _dc.FileNames();

        await ImportEverything();

        Assert.Equal(names, _dc.FileNames());
        Assert.Equal(before, _dc.Fingerprint());
    }

    // ── Planning ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Plan_IsThePlanOfThePlanner()
    {
        Seed();
        var source = await Read();

        var plan = _agent.Plan(source, Everything(source));

        Assert.Equal(5, plan.Transactions.Count);
        Assert.Equal(2, plan.NewAccounts.Count);
        Assert.Single(plan.Omitted);
    }

    // ── Importing ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Import_StoresTheAccounts_WithWhatTheyCameFrom()
    {
        Seed();

        await ImportEverything();

        var main = StoredAccount("acc-main");
        Assert.Equal(("Main", "CHF", false, 0m, 1), (main.Name, main.CurrencyCode, main.IsHidden, main.InitialBalance, main.SortOrder));
        var savings = StoredAccount("acc-sav");
        Assert.Equal(("Savings", "EUR", true, 0m, 2), (savings.Name, savings.CurrencyCode, savings.IsHidden, savings.InitialBalance, savings.SortOrder));
        Assert.Null(main.Icon);
        Assert.Equal(3, Counts().Accounts);
    }

    [Fact]
    public async Task Import_StoresTheTransactions_WithTheirCategoriesCounterpartiesAndTags()
    {
        Seed();

        await ImportEverything();

        Assert.Equal(5, Counts().Transactions);
        var expense = Stored("e1");
        Assert.Equal(("Expense", 25.5m, true, "Milk"), (expense.Type, expense.Amount, expense.IsDebit, expense.Description));
        Assert.Equal(new DateTimeOffset(2026, 3, 14, 10, 30, 0, TimeSpan.FromHours(1)), expense.TransactionDate);   // local time, no seconds
        Assert.Equal(new DateTimeOffset(2026, 3, 14, 10, 30, 0, TimeSpan.FromHours(1)).UtcTicks, expense.TransactionDateTicks);
        Assert.True(expense.IsImported);

        _context.ChangeTracker.Clear();
        Assert.Equal(new[] { "Food", "Cars", "Fuel", "Old category" }.Order(), _context.Categories.Select(c => c.Name).ToList().Order());
        Assert.Equal("Food", _context.Categories.Single(c => c.Id == expense.CategoryId).Name);
        var income = Stored("i1");
        Assert.Equal("Fuel", _context.Categories.Single(c => c.Id == income.CategoryId).Name);
        Assert.Equal(("Shop", "Payee"), _context.Counterparties.Where(c => c.Id == expense.CounterpartyId).Select(c => new { c.Name, c.Kind }).AsEnumerable().Select(c => (c.Name, c.Kind)).Single());
        Assert.Equal(("Employer", "Payer"), _context.Counterparties.Where(c => c.Id == income.CounterpartyId).Select(c => new { c.Name, c.Kind }).AsEnumerable().Select(c => (c.Name, c.Kind)).Single());
        Assert.Equal(["home"], _context.Tags.Select(t => t.Name));
        Assert.Single(_context.Set<TransactionTagEntity>().Where(l => l.TransactionId == expense.Id));
    }

    [Fact]
    public async Task Import_StoresTheTransfer_AsTwoLinkedLegs_AcrossCurrencies()
    {
        Seed();

        await ImportEverything();

        var debit  = Stored("out");
        var credit = Stored("in");
        Assert.Equal(credit.Id, debit.LinkedTransactionId);
        Assert.Equal(debit.Id, credit.LinkedTransactionId);
        Assert.Equal(("Transfer", 40m, true, "CHF"), (debit.Type, debit.Amount, debit.IsDebit, debit.CurrencyCode));
        Assert.Equal(("Transfer", 38m, false, "EUR"), (credit.Type, credit.Amount, credit.IsDebit, credit.CurrencyCode));
        Assert.Equal(0.95m, debit.ExchangeRate);
        Assert.Equal(0.95m, credit.ExchangeRate);
        Assert.Equal(StoredAccount("acc-main").Id, debit.AccountId);
        Assert.Equal(StoredAccount("acc-sav").Id, credit.AccountId);
    }

    [Fact]
    public async Task Import_StoresACorrectionOfTheBalance_AsABalanceAdjustment()
    {
        Seed();

        await ImportEverything();

        var adjustment = Stored("adj");
        Assert.Equal(("BalanceAdjustment", 10m, true), (adjustment.Type, adjustment.Amount, adjustment.IsDebit));
        Assert.Null(adjustment.CategoryId);
        _context.ChangeTracker.Clear();
        Assert.DoesNotContain(_context.Categories.Select(c => c.Name), n => n == "Balancing transaction");
    }

    [Fact]
    public async Task Import_GivesTheBalancesOfDebitAndCredit()
    {
        Seed();

        await ImportEverything();

        var sums = (await _transactions.FetchTransactionSumsByAccountAsync()).Value!;
        Assert.Equal(34.50m, sums[StoredAccount("acc-main").Id]);
        Assert.Equal(28.00m, sums[StoredAccount("acc-sav").Id]);
    }

    [Fact]
    public async Task Import_StampsEverythingWithTheTimeOfTheImport()
    {
        Seed();

        await ImportEverything();

        _context.ChangeTracker.Clear();
        var imported = _context.Transactions.AsNoTracking().Where(t => t.ExternalSource == ExternalSources.DebitAndCredit).ToList();
        Assert.Equal(5, imported.Count);
        Assert.All(imported, t =>
        {
            Assert.Equal(Now, t.ImportedAt);
            Assert.Equal(Now, t.CreatedAt);
            Assert.Equal(Now, t.UpdatedAt);
        });
    }

    [Fact]
    public async Task Import_ReportsWhatItDid()
    {
        Seed();

        var summary = await ImportEverything();

        Assert.Equal(5, summary.Imported);
        Assert.Equal(0, summary.AlreadyImported);
        Assert.Equal(1, summary.Omitted);
        Assert.Equal(0, summary.OmittedTransfers);
        Assert.Equal(0, summary.Errors);
        Assert.Equal(2, summary.NewAccounts);
        Assert.Equal(3, summary.NewCategories);   // Food, Cars, Fuel
        Assert.Equal(2, summary.NewCounterparties);
        Assert.Equal(1, summary.NewTags);
    }

    [Fact]
    public async Task Import_UsesAnExistingAccount_WhenTheUserAssignsIt()
    {
        Seed();
        var source = await Read();
        var request = new DebitAndCreditImportRequest
        {
            Accounts = new Dictionary<string, AccountChoice>
            {
                ["acc-main"] = AccountChoice.AssignTo(_oldAccountId), ["acc-sav"] = AccountChoice.CreateNew,
            },
            TimeZone = Zurich,
        };

        var result = await _agent.ImportAsync(source, request);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(1, result.Value!.NewAccounts);
        Assert.Equal(_oldAccountId, Stored("e1").AccountId);
        Assert.Equal(2, Counts().Accounts);
        _context.ChangeTracker.Clear();
        Assert.Null(_context.Accounts.AsNoTracking().Single(a => a.Id == _oldAccountId).ExternalId);   // an existing account is not changed
    }

    [Fact]
    public async Task Import_OfAnAccountWithoutTransactions_StoresTheAccount()
    {
        _dc.AddAccount("Empty", "CHF", uuid: "acc-empty");
        var source = await Read();

        var result = await _agent.ImportAsync(source, Everything(source));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal((2, 0), Counts());
        Assert.Equal("Empty", StoredAccount("acc-empty").Name);
    }

    [Fact]
    public async Task Import_IntoAnExistingAccountOnly_StoresTheTransactions_WithoutANewAccount()
    {
        var main = _dc.AddAccount("Main", "CHF", uuid: "acc-main");
        _dc.AddTransaction(main, 0, -7L, At(14), uuid: "e1");
        var source = await Read();
        var request = new DebitAndCreditImportRequest
        {
            Accounts = new Dictionary<string, AccountChoice> { ["acc-main"] = AccountChoice.AssignTo(_oldAccountId) }, TimeZone = Zurich,
        };

        var result = await _agent.ImportAsync(source, request);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(0, result.Value!.NewAccounts);
        Assert.Equal(1, result.Value.Imported);
        Assert.Equal((1, 1), Counts());
    }

    [Fact]
    public async Task Import_OfOnlySomeAccountsAndDates_StoresOnlyThem_AndCountsTheTransferThatIsLeftOut()
    {
        Seed();
        var source = await Read();
        var request = new DebitAndCreditImportRequest
        {
            Accounts = new Dictionary<string, AccountChoice> { ["acc-main"] = AccountChoice.CreateNew },
            From     = new DateOnly(2026, 3, 15),
            TimeZone = Zurich,
        };

        var result = await _agent.ImportAsync(source, request);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(1, result.Value!.OmittedTransfers);
        Assert.Equal(["i1"], _context.Transactions.AsNoTracking().Where(t => t.ExternalSource != null).Select(t => t.ExternalId!).ToList());
        Assert.Equal(2, Counts().Accounts);
    }

    [Fact]
    public async Task Import_OfNothing_IsASuccessWithZeros_AndChangesNothing()
    {
        Seed();
        var source = await Read();
        var request = new DebitAndCreditImportRequest { Accounts = new Dictionary<string, AccountChoice>(), TimeZone = Zurich };

        var result = await _agent.ImportAsync(source, request);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(0, result.Value!.Imported);
        Assert.Equal(0, result.Value.NewAccounts);
        Assert.Equal((1, 0), Counts());
        Assert.Null(result.Value.LogPath);
    }

    // ── Importing the same data again ────────────────────────────────────────────────────

    [Fact]
    public async Task ASecondImport_OfTheSameData_ImportsNothing()
    {
        Seed();
        await ImportEverything();
        var counts = Counts();

        var second = await ImportEverything();

        Assert.Equal(0, second.Imported);
        Assert.Equal(5, second.AlreadyImported);
        Assert.Equal(0, second.NewAccounts);
        Assert.Equal(0, second.NewCategories);
        Assert.Equal(counts, Counts());
    }

    [Fact]
    public async Task ATransactionThatWasEditedAfterTheImport_IsNotImportedAgain()
    {
        Seed();
        await ImportEverything();
        var mainId = StoredAccount("acc-main").Id;
        var original = (await _transactions.FetchByAccountAsync(mainId)).Value!.Single(t => t.ExternalId == "e1");
        // as the editing window does: a transaction built from the fields it shows
        var edited = new Transaction
        {
            Id = original.Id, AccountId = original.AccountId, Type = original.Type, Amount = original.Amount,
            ConvertedAmount = original.ConvertedAmount, Currency = original.Currency, AccountCurrencyCode = original.AccountCurrencyCode,
            ExchangeRate = original.ExchangeRate, Description = "Edited by the user", TransactionDate = original.TransactionDate,
            IsDebit = original.IsDebit, CreatedAt = original.CreatedAt, UpdatedAt = Now, IsImported = true, ImportedAt = original.ImportedAt,
        };
        Assert.True((await _transactions.UpdateAsync(edited)).IsSuccess);

        var second = await ImportEverything();

        Assert.Equal(0, second.Imported);
        Assert.Equal("Edited by the user", Stored("e1").Description);   // still the one that was imported, not a second copy
        Assert.Equal(5, Counts().Transactions);
    }

    [Fact]
    public async Task ATransactionThatWasDeletedAfterTheImport_ComesBackWithTheNextOne()
    {
        Seed();
        await ImportEverything();
        var mainId = StoredAccount("acc-main").Id;
        var income = (await _transactions.FetchByAccountAsync(mainId)).Value!.Single(t => t.ExternalId == "i1");
        Assert.True((await _transactions.DeleteAsync(income)).IsSuccess);
        Assert.Equal(4, Counts().Transactions);

        var second = await ImportEverything();

        Assert.Equal(1, second.Imported);
        Assert.Equal(5, Counts().Transactions);
    }

    [Fact]
    public async Task ATransferThatWasLeftOut_IsImportedWhenItsAccountIsSelectedLater()
    {
        Seed();
        var source = await Read();
        var onlyMain = new DebitAndCreditImportRequest
        {
            Accounts = new Dictionary<string, AccountChoice> { ["acc-main"] = AccountChoice.CreateNew }, TimeZone = Zurich,
        };
        Assert.True((await _agent.ImportAsync(source, onlyMain)).IsSuccess);
        Assert.Equal(new[] { "e1", "i1" }, _context.Transactions.AsNoTracking().Where(t => t.ExternalSource != null).Select(t => t.ExternalId!).ToList().Order());

        var second = await ImportEverything();

        Assert.Equal(3, second.Imported);   // the two legs of the transfer and the correction
        Assert.Equal(new[] { "adj", "e1", "i1", "in", "out" },
            _context.Transactions.AsNoTracking().Where(t => t.ExternalSource != null).Select(t => t.ExternalId!).ToList().Order());
    }

    [Fact]
    public async Task AStaleSource_CannotImportTheSameDataTwice_AndNothingIsChanged()
    {
        Seed();
        var source  = await Read();
        var request = Everything(source);
        Assert.True((await _agent.ImportAsync(source, request)).IsSuccess);
        var counts = Counts();

        var again = await _agent.ImportAsync(source, request);   // the source still says nothing was imported

        Assert.False(again.IsSuccess);
        Assert.Equal(counts, Counts());
    }

    // ── Left out, wrong, and the log ─────────────────────────────────────────────────────

    [Fact]
    public async Task WhatIsWrong_DoesNotInterruptTheImport_AndIsReported()
    {
        Seed();
        const long main = 1;   // the first account of the synthetic database
        _dc.AddTransaction(main, 0, -3L, At(19), category: _dc.AddCategory("Old category"), uuid: "archived-category");

        var summary = await ImportEverything();

        Assert.Equal(5, summary.Imported);
        Assert.Equal(1, summary.Errors);
        Assert.Equal(1, summary.Omitted);
        Assert.Equal(5, Counts().Transactions);
    }

    [Fact]
    public async Task WhenOnlyAnErrorIsThere_ALogIsWrittenToo()
    {
        Seed(withProblem: false);
        _dc.AddTransaction(1, 0, -3L, At(19), category: _dc.AddCategory("Old category"), uuid: "archived-category");

        var summary = await ImportEverything();

        Assert.Equal((0, 1), (summary.Omitted, summary.Errors));
        Assert.NotNull(summary.LogPath);
        Assert.Contains("Errors (1):", await File.ReadAllTextAsync(summary.LogPath!));
    }

    [Fact]
    public async Task WhenSomethingIsLeftOut_ALogIsWritten_NamedByTheTimeOfTheImport()
    {
        Seed();

        var summary = await ImportEverything();

        var expected = Path.Combine(_logFolder, "DebitAndCredit-20261204-111530.log");   // the local time, not UTC
        Assert.Equal(expected, summary.LogPath);
        Assert.Null(summary.LogError);
        var text = await File.ReadAllTextAsync(expected);
        Assert.Contains("Time: 2026-12-04 11:15:30", text);
        Assert.Contains("Main | 2026-03-18 10:30 | 0.00 |", text);
        Assert.NotEqual(0xEF, (await File.ReadAllBytesAsync(expected))[0]);   // no byte order mark
        Assert.Contains("The amount is 0.", text);
    }

    [Fact]
    public async Task WhenNothingIsLeftOutAndNothingIsWrong_NoLogIsWritten()
    {
        Seed(withProblem: false);

        var summary = await ImportEverything();

        Assert.Null(summary.LogPath);
        Assert.Null(summary.LogError);
        Assert.False(Directory.Exists(_logFolder));
    }

    [Fact]
    public async Task EveryImportGetsALogOfItsOwn_EvenInTheSameSecond()
    {
        Seed();

        var first  = await ImportEverything();
        var second = await ImportEverything();

        Assert.NotEqual(first.LogPath, second.LogPath);
        Assert.Equal("DebitAndCredit-20261204-111530-2.log", Path.GetFileName(second.LogPath));
        Assert.Equal(2, Directory.GetFiles(_logFolder).Length);
    }

    [Fact]
    public async Task ALogThatCannotBeWritten_DoesNotSpoilTheImport()
    {
        Seed();
        File.WriteAllText(_logFolder, "a file where the folder should be");

        var summary = await ImportEverything();

        Assert.Equal(5, summary.Imported);
        Assert.Null(summary.LogPath);
        Assert.False(string.IsNullOrWhiteSpace(summary.LogError));
        Assert.Equal(5, Counts().Transactions);
    }

    // ── Registration ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheAgent_CanBeRegisteredAndResolved()
    {
        var services = new ServiceCollection();
        services.AddCoreServices(Path.Combine(_root, "data.db"));
        services.AddDebitAndCreditImport(_home, _logFolder);

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope    = provider.CreateScope();

        Assert.IsType<DebitAndCreditImportAgent>(scope.ServiceProvider.GetRequiredService<IDebitAndCreditImportAgent>());
        Assert.StartsWith(_home, provider.GetRequiredService<DebitAndCreditLocator>().DatabasePath);
    }
}
