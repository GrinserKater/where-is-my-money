using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>The migration that adds the external id (the source and the id in it) of accounts and transactions.</summary>
public class ExternalIdsMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261130211028_RaiseAccountIconLength";

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    public ExternalIdsMigrationTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private long Scalar(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private void Run(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private void InsertAccount(string id, string? source = null, string? externalId = null) =>
        Run("INSERT INTO Accounts (Id, Name, CurrencyCode, InitialBalance, SortOrder, IsHidden, IsArchived, ExternalSource, ExternalId) " +
            $"VALUES ('{id}', '{id}', 'EUR', '0', 0, 0, 0, {Sql(source)}, {Sql(externalId)})");

    private void InsertTransaction(string id, string? source = null, string? externalId = null) =>
        Run("INSERT INTO Transactions (Id, AccountId, Type, Amount, ConvertedAmount, CurrencyCode, AccountCurrencyCode, " +
            "ExchangeRate, TransactionDate, TransactionDateTicks, IsDebit, IsEdited, IsScheduled, ApplyAtTransactionDate, " +
            "CreatedAt, UpdatedAt, IsImported, ExternalSource, ExternalId) VALUES " +
            $"('{id}', 'a', 'Expense', '1', '1', 'EUR', 'EUR', '1', '2026-01-01 00:00:00+00:00', 0, 1, 0, 0, 0, " +
            $"'2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', 0, {Sql(source)}, {Sql(externalId)})");

    private static string Sql(string? text) => text is null ? "NULL" : $"'{text}'";

    private void MigrateAndSeed()
    {
        _context.Database.Migrate();
        Run("INSERT INTO Currencies (Code, Name) VALUES ('EUR', 'Euro')");
        InsertAccount("a");
    }

    // ── What the migration does to the data that exists ─────────────────────────

    [Fact]
    public void ExistingAccountsAndTransactions_HaveNoExternalId_AfterMigrating()
    {
        var migrator = _context.GetService<IMigrator>();
        migrator.Migrate(PreviousMigration);
        Run("INSERT INTO Currencies (Code, Name) VALUES ('EUR', 'Euro')");
        Run("INSERT INTO Accounts (Id, Name, CurrencyCode, InitialBalance, SortOrder, IsHidden, IsArchived) " +
            "VALUES ('a', 'Main', 'EUR', '0', 0, 0, 0)");
        Run("INSERT INTO Transactions (Id, AccountId, Type, Amount, ConvertedAmount, CurrencyCode, AccountCurrencyCode, " +
            "ExchangeRate, TransactionDate, TransactionDateTicks, IsDebit, IsEdited, IsScheduled, ApplyAtTransactionDate, " +
            "CreatedAt, UpdatedAt, IsImported) VALUES ('t', 'a', 'Expense', '1', '1', 'EUR', 'EUR', '1', " +
            "'2026-01-01 00:00:00+00:00', 0, 1, 0, 0, 0, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', 0)");

        migrator.Migrate();

        Assert.Equal(1, Scalar("SELECT COUNT(*) FROM Accounts WHERE Id = 'a' AND ExternalSource IS NULL AND ExternalId IS NULL"));
        Assert.Equal(1, Scalar("SELECT COUNT(*) FROM Transactions WHERE Id = 't' AND ExternalSource IS NULL AND ExternalId IS NULL"));
    }

    [Fact]
    public void TheModel_HasNoPendingChanges()
    {
        _context.Database.Migrate();

        Assert.False(_context.GetService<IMigrationsModelDiffer>().HasDifferences(
            _context.GetService<IMigrationsAssembly>().ModelSnapshot?.Model.GetRelationalModel(),
            _context.GetService<IDesignTimeModel>().Model.GetRelationalModel()));
    }

    // ── The uniqueness: one (source, id) at most, many without an external id ────

    [Fact]
    public void TwoAccounts_WithTheSameSourceAndId_AreRefused()
    {
        MigrateAndSeed();
        InsertAccount("one", ExternalSources.DebitAndCredit, "u-1");

        Assert.Throws<SqliteException>(() => InsertAccount("two", ExternalSources.DebitAndCredit, "u-1"));
    }

    [Fact]
    public void TwoTransactions_WithTheSameSourceAndId_AreRefused()
    {
        MigrateAndSeed();
        InsertTransaction("one", ExternalSources.DebitAndCredit, "u-1");

        Assert.Throws<SqliteException>(() => InsertTransaction("two", ExternalSources.DebitAndCredit, "u-1"));
    }

    [Fact]
    public void TheSameId_InAnotherSource_IsAllowed()
    {
        MigrateAndSeed();
        InsertAccount("one", ExternalSources.DebitAndCredit, "u-1");
        InsertTransaction("t-one", ExternalSources.DebitAndCredit, "u-1");

        InsertAccount("two", "Other", "u-1");
        InsertTransaction("t-two", "Other", "u-1");

        Assert.Equal(2, Scalar("SELECT COUNT(*) FROM Accounts WHERE ExternalId = 'u-1'"));
        Assert.Equal(2, Scalar("SELECT COUNT(*) FROM Transactions WHERE ExternalId = 'u-1'"));
    }

    [Fact]
    public void ManyAccountsAndTransactions_WithoutAnExternalId_AreAllowed()
    {
        MigrateAndSeed();
        InsertAccount("b");
        InsertAccount("c");
        InsertTransaction("t1");
        InsertTransaction("t2");
        InsertTransaction("t3");

        Assert.Equal(3, Scalar("SELECT COUNT(*) FROM Accounts"));
        Assert.Equal(3, Scalar("SELECT COUNT(*) FROM Transactions"));
    }

    // ── What the model declares ─────────────────────────────────────────────────

    [Theory]
    [InlineData(typeof(TransactionEntity), "ExternalSource", 32)]
    [InlineData(typeof(TransactionEntity), "ExternalId",     64)]
    [InlineData(typeof(AccountEntity),     "ExternalSource", 32)]
    [InlineData(typeof(AccountEntity),     "ExternalId",     64)]
    public void TheDatabase_DeclaresTheMaxLengthOfTheExternalId(Type entity, string property, int expected)
    {
        var declared = _context.Model.FindEntityType(entity)!.FindProperty(property)!;

        Assert.Equal(expected, declared.GetMaxLength());
        Assert.True(declared.IsNullable);
    }

    [Fact]
    public void TheConstants_AreTheOnesTheDatabaseDeclares()
    {
        Assert.Equal("DebitAndCredit", ExternalSources.DebitAndCredit);
        Assert.Equal(32, ExternalSources.MaxSourceLength);
        Assert.Equal(64, ExternalSources.MaxIdLength);
    }
}

/// <summary>The external id is written once, when the object is stored; no later update (an edit, hiding, sorting) changes it.</summary>
public class ExternalIdsAreWrittenOnceTests : IDisposable
{
    private readonly SqliteConnection        _connection;
    private readonly AppDbContext            _context;
    private readonly AccountRepository       _accounts;
    private readonly TransactionRepository   _transactions;
    private readonly Guid _accountId     = Guid.CreateVersion7();
    private readonly Guid _transactionId = Guid.CreateVersion7();

    public ExternalIdsAreWrittenOnceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _accounts     = new AccountRepository(_context);
        _transactions = new TransactionRepository(_context);

        _context.Add(new CurrencyEntity { Code = "EUR", Name = "Euro" });
        _context.Add(new AccountEntity
        {
            Id = _accountId, Name = "Main", CurrencyCode = "EUR",
            ExternalSource = ExternalSources.DebitAndCredit, ExternalId = "account-1",
        });
        _context.Add(Transaction(_transactionId, ExternalSources.DebitAndCredit, "tx-1"));
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private TransactionEntity Transaction(Guid id, string? source, string? externalId, string? description = null)
    {
        var date = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        return new TransactionEntity
        {
            Id = id, AccountId = _accountId, Type = "Expense", Amount = 5m, ConvertedAmount = 5m,
            CurrencyCode = "EUR", AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
            TransactionDate = date, TransactionDateTicks = date.UtcTicks, Description = description,
            CreatedAt = date, UpdatedAt = date, ExternalSource = source, ExternalId = externalId,
        };
    }

    private (string? Source, string? Id) StoredAccount()
    {
        _context.ChangeTracker.Clear();
        var a = _context.Set<AccountEntity>().AsNoTracking().Single(x => x.Id == _accountId);
        return (a.ExternalSource, a.ExternalId);
    }

    private (string? Source, string? Id, string? Description) StoredTransaction()
    {
        _context.ChangeTracker.Clear();
        var t = _context.Set<TransactionEntity>().AsNoTracking().Single(x => x.Id == _transactionId);
        return (t.ExternalSource, t.ExternalId, t.Description);
    }

    [Fact]
    public async Task AnAccount_KeepsItsExternalId_WhenItIsUpdatedWithoutOne()
    {
        var result = await _accounts.UpdateAsync(new AccountEntity { Id = _accountId, Name = "Renamed", CurrencyCode = "EUR" });

        Assert.True(result.IsSuccess);
        Assert.Equal((ExternalSources.DebitAndCredit, "account-1"), StoredAccount());
        Assert.Equal("Renamed", _context.Set<AccountEntity>().AsNoTracking().Single().Name);
    }

    [Fact]
    public async Task AnAccount_KeepsItsExternalId_WhenItIsUpdatedWithAnotherOne()
    {
        var result = await _accounts.UpdateAsync(new AccountEntity
        {
            Id = _accountId, Name = "Main", CurrencyCode = "EUR", ExternalSource = "Other", ExternalId = "x",
        });

        Assert.True(result.IsSuccess);
        Assert.Equal((ExternalSources.DebitAndCredit, "account-1"), StoredAccount());
    }

    [Fact]
    public async Task AccountsKeepTheirExternalIds_WhenTheyAreReordered()
    {
        var result = await _accounts.UpdateRangeAsync([
            new AccountEntity { Id = _accountId, Name = "Main", CurrencyCode = "EUR", SortOrder = 7 }]);

        Assert.True(result.IsSuccess);
        Assert.Equal((ExternalSources.DebitAndCredit, "account-1"), StoredAccount());
        Assert.Equal(7, _context.Set<AccountEntity>().AsNoTracking().Single().SortOrder);
    }

    [Fact]
    public async Task ATransaction_KeepsItsExternalId_WhenItIsUpdatedWithoutOne()
    {
        var result = await _transactions.UpdateAsync(Transaction(_transactionId, null, null, description: "Edited"));

        Assert.True(result.IsSuccess);
        Assert.Equal((ExternalSources.DebitAndCredit, "tx-1", "Edited"), StoredTransaction());
    }

    [Fact]
    public async Task ATransaction_KeepsItsExternalId_WhenItIsUpdatedWithAnotherOne()
    {
        var result = await _transactions.UpdateAsync(Transaction(_transactionId, "Other", "x", description: "Edited"));

        Assert.True(result.IsSuccess);
        Assert.Equal((ExternalSources.DebitAndCredit, "tx-1", "Edited"), StoredTransaction());
    }

    [Fact]
    public async Task AnObjectStoredWithoutAnExternalId_CannotGetOneLater()
    {
        var plain = Guid.CreateVersion7();
        await _transactions.AddAsync(Transaction(plain, null, null));

        await _transactions.UpdateAsync(Transaction(plain, ExternalSources.DebitAndCredit, "late"));

        _context.ChangeTracker.Clear();
        var stored = _context.Set<TransactionEntity>().AsNoTracking().Single(x => x.Id == plain);
        Assert.Null(stored.ExternalSource);
        Assert.Null(stored.ExternalId);
    }
}
