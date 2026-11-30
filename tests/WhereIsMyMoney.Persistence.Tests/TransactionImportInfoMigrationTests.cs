using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using WhereIsMyMoney.Persistence;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>The migration that adds the import info: transactions stored before it are not imported.</summary>
public class TransactionImportInfoMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261121134752_AddTags";

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    public TransactionImportInfoMigrationTests()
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

    [Fact]
    public void ExistingTransactions_AreNotImported_AfterMigrating()
    {
        var migrator = _context.GetService<IMigrator>();
        migrator.Migrate(PreviousMigration);
        Run("INSERT INTO Currencies (Code, Name) VALUES ('EUR', 'Euro')");
        Run("INSERT INTO Accounts (Id, Name, CurrencyCode, InitialBalance, SortOrder, IsHidden, IsArchived) " +
            "VALUES ('a', 'Main', 'EUR', '0', 0, 0, 0)");
        Run("INSERT INTO Transactions (Id, AccountId, Type, Amount, ConvertedAmount, CurrencyCode, AccountCurrencyCode, " +
            "ExchangeRate, TransactionDate, TransactionDateTicks, IsDebit, IsEdited, IsScheduled, ApplyAtTransactionDate, " +
            "CreatedAt, UpdatedAt) VALUES ('t', 'a', 'Expense', '1', '1', 'EUR', 'EUR', '1', '2026-01-01 00:00:00+00:00', " +
            "0, 1, 0, 0, 0, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00')");

        migrator.Migrate();

        Assert.Equal(0, Scalar("SELECT IsImported FROM Transactions WHERE Id = 't'"));
        Assert.Equal(1, Scalar("SELECT COUNT(*) FROM Transactions WHERE Id = 't' AND ImportedAt IS NULL"));
    }

    [Fact]
    public void TheModel_HasNoPendingChanges()
    {
        _context.Database.Migrate();

        Assert.False(_context.GetService<IMigrationsModelDiffer>().HasDifferences(
            _context.GetService<IMigrationsAssembly>().ModelSnapshot?.Model.GetRelationalModel(),
            _context.GetService<IDesignTimeModel>().Model.GetRelationalModel()));
    }
}

/// <summary>The length limits the database configuration declares for the text fields.</summary>
public class FieldLengthConfigurationTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    public FieldLengthConfigurationTests()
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

    [Theory]
    [InlineData(typeof(Entities.TransactionEntity),  "Description", 256)]
    [InlineData(typeof(Entities.TransactionEntity),  "Note",        512)]
    [InlineData(typeof(Entities.AccountEntity),      "Name",        128)]
    [InlineData(typeof(Entities.AccountGroupEntity), "Name",        100)]
    [InlineData(typeof(Entities.CategoryEntity),     "Name",        128)]
    [InlineData(typeof(Entities.CounterpartyEntity), "Name",        128)]
    [InlineData(typeof(Entities.TagEntity),          "Name",        25)]
    public void TheDatabase_DeclaresTheMaxLength(Type entity, string property, int expected)
    {
        var declared = _context.Model.FindEntityType(entity)!.FindProperty(property)!.GetMaxLength();

        Assert.Equal(expected, declared);
    }

    [Fact]
    public void TheEntityConstants_AreTheOnesTheDatabaseDeclares()
    {
        Assert.Equal(256, Entities.TransactionEntity.DescriptionMaxLength);
        Assert.Equal(512, Entities.TransactionEntity.NoteMaxLength);
        Assert.Equal(128, Entities.AccountEntity.MaxNameLength);
        Assert.Equal(100, Entities.AccountGroupEntity.MaxNameLength);
        Assert.Equal(128, Entities.CategoryEntity.MaxNameLength);
        Assert.Equal(128, Entities.CounterpartyEntity.MaxNameLength);
    }
}
