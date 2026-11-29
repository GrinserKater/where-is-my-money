using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using WhereIsMyMoney.Persistence;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// The migration that lowers the declared lengths of the transaction description (256), the transaction note (512) and the
/// account name (128): what is stored already, also when it is longer than the new limits, is kept as it is (#41).
/// </summary>
public class FieldLengthsMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261124195536_AddTransactionImportInfo";

    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    public FieldLengthsMigrationTests()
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
    public void ValuesLongerThanTheNewLimits_AreKept_AfterMigrating()
    {
        var migrator = _context.GetService<IMigrator>();
        migrator.Migrate(PreviousMigration);
        Run("INSERT INTO Currencies (Code, Name) VALUES ('EUR', 'Euro')");
        Run($"INSERT INTO Accounts (Id, Name, CurrencyCode, InitialBalance, SortOrder, IsHidden, IsArchived) " +
            $"VALUES ('a', '{new string('n', 200)}', 'EUR', '0', 0, 0, 0)");
        Run("INSERT INTO Transactions (Id, AccountId, Type, Amount, ConvertedAmount, CurrencyCode, AccountCurrencyCode, " +
            "ExchangeRate, Description, Note, TransactionDate, TransactionDateTicks, IsDebit, IsEdited, IsScheduled, " +
            "ApplyAtTransactionDate, CreatedAt, UpdatedAt) VALUES ('t', 'a', 'Expense', '1', '1', 'EUR', 'EUR', '1', " +
            $"'{new string('d', 400)}', '{new string('o', 1000)}', '2026-01-01 00:00:00+00:00', 0, 1, 0, 0, 0, " +
            "'2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00')");

        migrator.Migrate();

        Assert.Equal(1, Scalar("SELECT COUNT(*) FROM Accounts"));
        Assert.Equal(1, Scalar("SELECT COUNT(*) FROM Transactions"));
        Assert.Equal(200, Scalar("SELECT LENGTH(Name) FROM Accounts WHERE Id = 'a'"));
        Assert.Equal(400, Scalar("SELECT LENGTH(Description) FROM Transactions WHERE Id = 't'"));
        Assert.Equal(1000, Scalar("SELECT LENGTH(Note) FROM Transactions WHERE Id = 't'"));
    }

    [Fact]
    public void TheModelSnapshot_RecordsTheDeclaredLengths()
    {
        // the model differ of SQLite does not see a changed length (the column is TEXT), so nothing else notices a stale snapshot
        var snapshot = _context.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
        var model    = _context.GetService<IDesignTimeModel>().Model;

        var checkedProperties = 0;
        foreach (var entity in model.GetEntityTypes())
        foreach (var property in entity.GetProperties().Where(p => p.ClrType == typeof(string)))
        {
            var recorded = snapshot.FindEntityType(entity.Name)!.FindProperty(property.Name)!.GetMaxLength();
            Assert.True(recorded == property.GetMaxLength(),
                $"{entity.ShortName()}.{property.Name}: snapshot {recorded}, model {property.GetMaxLength()}");
            checkedProperties++;
        }

        Assert.True(checkedProperties > 10);
    }
}
