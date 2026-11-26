using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>Preparing and doing an import with the real agents on a real (in memory) database.</summary>
public class TransactionImportAgentTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;

    private readonly ITransactionAgent       _transactions;
    private readonly IAccountAgent           _accounts;
    private readonly ICategoryAgent          _categories;
    private readonly ICounterpartyAgent      _counterparties;
    private readonly ITagAgent               _tags;
    private readonly ITransactionImportAgent _agent;

    private readonly Guid _accountId         = Guid.CreateVersion7();
    private readonly Guid _archivedAccountId = Guid.CreateVersion7();
    private readonly Guid _foodId            = Guid.CreateVersion7();
    private readonly Guid _shopId            = Guid.CreateVersion7();
    private readonly Guid _tripTagId         = Guid.CreateVersion7();

    public TransactionImportAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _transactions   = new TransactionAgent(new TransactionRepository(_context));
        _accounts       = new AccountAgent(new AccountRepository(_context));
        _categories     = new CategoryAgent(new CategoryRepository(_context), _transactions);
        _counterparties = new CounterpartyAgent(new CounterpartyRepository(_context), _transactions);
        _tags           = new TagAgent(new TagRepository(_context), _transactions);
        _agent = new TransactionImportAgent(
            new TransactionImportRepository(_context),
            _accounts, new CurrencyAgent(new CurrencyRepository(_context)), _categories, _counterparties, _tags);

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new CurrencyEntity { Code = "CHF", Name = "Franc", Symbol = "Fr" },
            new AccountEntity  { Id = _accountId,         Name = "Main",     CurrencyCode = "CHF", InitialBalance = 100m, SortOrder = 0 },
            new AccountEntity  { Id = _archivedAccountId, Name = "Archived", CurrencyCode = "CHF", InitialBalance = 0m,   SortOrder = 1, IsArchived = true },
            new CategoryEntity     { Id = _foodId, Name = "Food" },
            new CounterpartyEntity { Id = _shopId, Name = "Shop", Kind = "Payee" },
            new TagEntity          { Id = _tripTagId, Name = "trip" });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static string Row(string timestamp = "2026-03-14 09:30", string total = "25", string extra = "") =>
        $$"""{"Type":"Expense","Timestamp":"{{timestamp}}","Total":{{total}},"TransactionCurrency":"CHF","AccountCurrency":"CHF"{{extra}}}""";

    private static string File(params string[] rows) => "[" + string.Join(",", rows) + "]";

    private (int Transactions, int Categories, int Counterparties, int Tags) Counts()
    {
        _context.ChangeTracker.Clear();
        return (_context.Transactions.Count(), _context.Categories.Count(), _context.Counterparties.Count(), _context.Tags.Count());
    }

    private async Task<ImportPlan> Prepare(string json, Guid? accountId = null)
    {
        var result = await _agent.PrepareAsync(accountId ?? _accountId, json);
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    // ── Preparing ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Prepare_ReportsAnErrorOfTheFile_InThePlan_WithoutLookingAtTheData()
    {
        // The account does not exist, yet the answer is the error of the file: nothing else was read.
        var result = await _agent.PrepareAsync(Guid.CreateVersion7(), "{ not json");

        Assert.True(result.IsSuccess);
        Assert.StartsWith("The file is not valid JSON", result.Value!.FileError);
        Assert.True(result.Value.HasErrors);
    }

    [Fact]
    public async Task Prepare_FailsForAnAccountThatDoesNotExist()
    {
        var result = await _agent.PrepareAsync(Guid.CreateVersion7(), File(Row()));

        Assert.False(result.IsSuccess);
        Assert.Equal("The account was not found.", result.Error!.Message);
    }

    [Fact]
    public async Task Prepare_ReportsAnArchivedAccount_InThePlan()
    {
        var plan = await Prepare(File(Row()), _archivedAccountId);

        Assert.Equal("The account is archived: transactions cannot be imported into it.", plan.FileError);
    }

    [Fact]
    public async Task Prepare_ReportsTheProblemsOfTheRows_InThePlan_NotAsAFailure()
    {
        var plan = await Prepare(File(Row(total: "0"), Row()));

        Assert.True(plan.HasErrors);
        Assert.Equal([(1, "Total")], plan.Errors.Select(e => (e.Row, e.Field!)));
        Assert.Single(plan.Transactions);
    }

    [Fact]
    public async Task Prepare_UsesWhatExists_AndPlansWhatIsMissing()
    {
        var plan = await Prepare(File(
            Row(extra: ",\"Category\":\"food\",\"Counterparty\":\"SHOP\",\"Tags\":[\"Trip\"]"),
            Row(extra: ",\"Category\":\"Fun > Games\",\"Counterparty\":\"Arcade\",\"Tags\":[\"new\"]")));

        Assert.Empty(plan.Errors);
        Assert.Equal(["Fun", "Games"], plan.NewCategories.Select(c => c.Name));
        Assert.Equal(["Arcade"], plan.NewCounterparties.Select(c => c.Name));
        Assert.Equal(["new"], plan.NewTags.Select(t => t.Name));
        Assert.Equal(_foodId, plan.Transactions[0].CategoryId);
        Assert.Equal(_shopId, plan.Transactions[0].CounterpartyId);
        Assert.Equal([_tripTagId], plan.Transactions[0].TagIds);
    }

    [Fact]
    public async Task Prepare_StoresNothing()
    {
        var before = Counts();

        await Prepare(File(Row(extra: ",\"Category\":\"Fun\",\"Counterparty\":\"Arcade\",\"Tags\":[\"new\"]")));

        Assert.Equal(before, Counts());
    }

    [Fact]
    public async Task Prepare_ChecksTheCurrenciesOfTheDatabase()
    {
        var plan = await Prepare(File(Row().Replace("\"CHF\",\"AccountCurrency\"", "\"JPY\",\"AccountCurrency\"")));

        Assert.Equal(["TransactionCurrency"], plan.Errors.Select(e => e.Field!));
    }

    // ── Data that cannot be read ─────────────────────────────────────────────────────────

    private void Break(string table)
    {
        foreach (var sql in new[] { "PRAGMA foreign_keys = OFF", $"DROP TABLE \"{table}\"" })
        {
            using var command = _connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        _context.ChangeTracker.Clear();
    }

    [Theory]
    [InlineData("Accounts")]
    [InlineData("Categories")]
    [InlineData("Counterparties")]
    [InlineData("Tags")]
    public async Task Prepare_Fails_WhenTheDataCannotBeRead(string table)
    {
        Break(table);

        var result = await _agent.PrepareAsync(_accountId, File(Row()));

        Assert.False(result.IsSuccess);
        Assert.NotNull(result.Error);
        Assert.IsNotType<InvalidOperationException>(result.Error);
    }

    private sealed class FailingCurrencyAgent(Exception error) : ICurrencyAgent
    {
        public Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync() =>
            Task.FromResult(Result<IReadOnlyList<Currency>>.Failure(error));
    }

    [Fact]
    public async Task Prepare_Fails_WithTheCause_WhenTheCurrenciesCannotBeRead()
    {
        var cause = new InvalidOperationException("no currencies");
        var agent = new TransactionImportAgent(
            new TransactionImportRepository(_context), _accounts, new FailingCurrencyAgent(cause), _categories, _counterparties, _tags);

        var result = await agent.PrepareAsync(_accountId, File(Row()));

        Assert.False(result.IsSuccess);
        Assert.Same(cause, result.Error);
    }

    [Fact]
    public async Task Import_Fails_WithTheCause_WhenTheAccountCannotBeRead()
    {
        var plan = await Prepare(File(Row()));
        Break("Accounts");

        var result = await _agent.ImportAsync(plan);

        Assert.False(result.IsSuccess);
        Assert.IsNotType<InvalidOperationException>(result.Error);
    }

    // ── Importing ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Import_StoresTheTransactions_AndReturnsTheirNumber()
    {
        var plan = await Prepare(File(Row(), Row("2026-03-15 10:00", "7.5"), Row("2026-03-16 11:00", "1")));

        var result = await _agent.ImportAsync(plan);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value);
        var stored = (await _transactions.FetchByAccountAsync(_accountId)).Value!;
        Assert.Equal(3, stored.Count);
        Assert.Equal([1m, 7.5m, 25m], stored.Select(t => t.Amount).OrderBy(a => a));
    }

    [Fact]
    public async Task Import_MarksTheTransactionsAsImported_AllAtTheSameMoment()
    {
        var before = DateTimeOffset.UtcNow;
        var plan   = await Prepare(File(Row(), Row("2026-03-15 10:00"), Row("2026-03-16 11:00")));

        await _agent.ImportAsync(plan);
        var after  = DateTimeOffset.UtcNow;

        var stored = (await _transactions.FetchByAccountAsync(_accountId)).Value!;
        Assert.All(stored, t =>
        {
            Assert.True(t.IsImported);
            Assert.NotNull(t.ImportedAt);
            Assert.InRange(t.ImportedAt!.Value, before, after);
            Assert.Equal(t.ImportedAt, t.CreatedAt);
            Assert.Equal(t.ImportedAt, t.UpdatedAt);
            Assert.False(t.IsEdited);
        });
        Assert.Single(stored.Select(t => t.ImportedAt).Distinct());
    }

    [Fact]
    public async Task Import_KeepsTheDateAsWritten()
    {
        var plan = await Prepare(File(Row("2026-07-01 23:45")));

        await _agent.ImportAsync(plan);

        var stored = Assert.Single((await _transactions.FetchByAccountAsync(_accountId)).Value!);
        Assert.Equal(new DateTime(2026, 7, 1, 23, 45, 0), stored.TransactionDate.DateTime);
        Assert.Equal(new DateTime(2026, 7, 1, 23, 45, 0), stored.TransactionDate.LocalDateTime);
    }

    [Fact]
    public async Task Import_CreatesWhatIsMissing_AndLinksIt()
    {
        var plan = await Prepare(File(
            Row(extra: ",\"Category\":\"Fun > Games\",\"Counterparty\":\"Arcade\",\"Tags\":[\"new\",\"trip\"]"),
            Row("2026-03-15 10:00", extra: ",\"Category\":\"fun\",\"Counterparty\":\"arcade\",\"Tags\":[\"NEW\"]")));

        var result = await _agent.ImportAsync(plan);

        Assert.True(result.IsSuccess);
        var categories = (await _categories.FetchAllAsync()).Value!;
        var fun   = Assert.Single(categories, c => c.Name == "Fun");
        var games = Assert.Single(categories, c => c.Name == "Games");
        Assert.Null(fun.ParentId);
        Assert.Equal(fun.Id, games.ParentId);
        Assert.Equal(3, categories.Count);

        var arcade = Assert.Single((await _counterparties.FetchAllAsync()).Value!, c => c.Name == "Arcade");
        Assert.Equal(CounterpartyKind.Payee, arcade.Kind);

        var tags = (await _tags.FetchAllAsync()).Value!;
        var created = Assert.Single(tags, t => t.Name == "new");
        Assert.Equal(2, tags.Count);

        var stored = (await _transactions.FetchByAccountAsync(_accountId)).Value!.OrderBy(t => t.TransactionDate).ToList();
        Assert.Equal(games.Id, stored[0].CategoryId);
        Assert.Equal(fun.Id, stored[1].CategoryId);
        Assert.All(stored, t => Assert.Equal(arcade.Id, t.CounterpartyId));
        Assert.Equal(new[] { created.Id, _tripTagId }.Order(), stored[0].TagIds.Order());
        Assert.Equal([created.Id], stored[1].TagIds);
    }

    [Fact]
    public async Task Import_UsesTheExistingCategoriesCounterpartiesAndTags_WithoutCreatingCopies()
    {
        var plan = await Prepare(File(Row(extra: ",\"Category\":\"FOOD\",\"Counterparty\":\"shop\",\"Tags\":[\"TRIP\"]")));
        var before = Counts();

        await _agent.ImportAsync(plan);

        Assert.Equal((before.Transactions + 1, before.Categories, before.Counterparties, before.Tags), Counts());
        var stored = Assert.Single((await _transactions.FetchByAccountAsync(_accountId)).Value!);
        Assert.Equal(_foodId, stored.CategoryId);
        Assert.Equal(_shopId, stored.CounterpartyId);
        Assert.Equal([_tripTagId], stored.TagIds);
    }

    [Fact]
    public async Task Import_ChangesTheBalanceOfTheAccount_ByTheAmountsInTheCurrencyOfTheAccount()
    {
        var income  = Row("2026-03-14 09:30", "1000").Replace("\"Expense\"", "\"Income\"");
        var foreign = Row("2026-03-15 09:30", "100").Replace("\"TransactionCurrency\":\"CHF\"", "\"TransactionCurrency\":\"EUR\"")
                                                    .Replace("}", ",\"Ratio\":0.9}");
        var plan = await Prepare(File(Row(total: "25.50"), income, foreign));
        Assert.Empty(plan.Errors);

        await _agent.ImportAsync(plan);

        var sums = (await _transactions.FetchTransactionSumsByAccountAsync()).Value!;
        Assert.Equal(1000m - 25.50m - 90m, sums[_accountId]);
    }

    [Fact]
    public async Task Import_StoresTheRatio_AndTheCurrencyOfTheTransaction()
    {
        var plan = await Prepare(File(
            Row(total: "100").Replace("\"TransactionCurrency\":\"CHF\"", "\"TransactionCurrency\":\"EUR\"").Replace("}", ",\"Ratio\":0.9}")));

        await _agent.ImportAsync(plan);

        var stored = Assert.Single((await _transactions.FetchByAccountAsync(_accountId)).Value!);
        Assert.Equal("EUR", stored.Currency.Code);
        Assert.Equal("CHF", stored.AccountCurrencyCode);
        Assert.Equal(0.9m, stored.ExchangeRate);
        Assert.Equal(100m, stored.Amount);
        Assert.Equal(90m, stored.ConvertedAmount);
    }

    // ── Refusals ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Import_RefusesAPlanWithProblems_AndStoresNothing()
    {
        var plan   = await Prepare(File(Row(), Row(total: "0", extra: ",\"Category\":\"Fun\"")));
        var before = Counts();

        var result = await _agent.ImportAsync(plan);

        Assert.False(result.IsSuccess);
        Assert.Equal("The import has problems and cannot be done.", result.Error!.Message);
        Assert.Equal(before, Counts());
    }

    [Fact]
    public async Task Import_RefusesAPlanOfAFileThatCouldNotBeRead()
    {
        var plan = await Prepare("[]");

        var result = await _agent.ImportAsync(plan);

        Assert.False(result.IsSuccess);
        Assert.Equal("The import has problems and cannot be done.", result.Error!.Message);
    }

    [Fact]
    public async Task Import_RefusesAnEmptyPlan()
    {
        var result = await _agent.ImportAsync(new ImportPlan());

        Assert.False(result.IsSuccess);
        Assert.Equal("There is nothing to import.", result.Error!.Message);
    }

    [Fact]
    public async Task Import_RefusesAnAccountArchivedAfterThePreview()
    {
        var plan    = await Prepare(File(Row(extra: ",\"Category\":\"Fun\"")));
        var account = (await _accounts.FetchAccountByIdAsync(_accountId)).Value!;
        await _accounts.UpdateAccountAsync(account with { IsArchived = true });
        _context.ChangeTracker.Clear();
        var before = Counts();

        var result = await _agent.ImportAsync(plan);

        Assert.False(result.IsSuccess);
        Assert.Equal("The account is archived: transactions cannot be imported into it.", result.Error!.Message);
        Assert.Equal(before, Counts());
    }

    [Fact]
    public async Task Import_RefusesAnAccountDeletedAfterThePreview()
    {
        var plan    = await Prepare(File(Row()));
        var account = (await _accounts.FetchAccountByIdAsync(_accountId)).Value!;
        await _accounts.DeleteAccountAsync(account);
        _context.ChangeTracker.Clear();

        var result = await _agent.ImportAsync(plan);

        Assert.False(result.IsSuccess);
        Assert.Equal("The account was not found.", result.Error!.Message);
    }

    [Fact]
    public async Task Import_OfThePlanTwice_DoesNotDuplicateAnything()
    {
        var plan = await Prepare(File(Row(extra: ",\"Category\":\"Fun\",\"Tags\":[\"new\"]"), Row("2026-03-15 10:00")));
        Assert.True((await _agent.ImportAsync(plan)).IsSuccess);
        var afterFirst = Counts();

        var second = await _agent.ImportAsync(plan);

        Assert.False(second.IsSuccess);
        Assert.Equal(afterFirst, Counts());
    }

    [Fact]
    public async Task Import_StoresNothing_WhenTheDatabaseRefusesAPartOfIt()
    {
        var plan = await Prepare(File(Row(extra: ",\"Category\":\"Fun > Games\",\"Counterparty\":\"Arcade\",\"Tags\":[\"new\"]"), Row("2026-03-15 10:00")));
        Assert.Empty(plan.Errors);
        // The currency of the second transaction is not in the database: the whole import has to fail.
        var broken = plan with
        {
            Transactions = [plan.Transactions[0], plan.Transactions[1] with { Currency = new Currency { Code = "XXX", Name = "None" } }],
        };
        var before = Counts();

        var result = await _agent.ImportAsync(broken);

        Assert.False(result.IsSuccess);
        Assert.Equal(before, Counts());
    }

    [Fact]
    public async Task Import_CanBeDoneAgain_AfterAFailure()
    {
        var plan   = await Prepare(File(Row(extra: ",\"Category\":\"Fun\"")));
        var broken = plan with { Transactions = [plan.Transactions[0] with { Currency = new Currency { Code = "XXX", Name = "None" } }] };
        Assert.False((await _agent.ImportAsync(broken)).IsSuccess);

        var result = await _agent.ImportAsync(plan);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value);
    }

    [Fact]
    public async Task TheImportedTransactions_CanBeEdited_AndKeepTheImportInfo()
    {
        var plan = await Prepare(File(Row()));
        await _agent.ImportAsync(plan);
        var imported = Assert.Single((await _transactions.FetchByAccountAsync(_accountId)).Value!);
        _context.ChangeTracker.Clear();

        await _transactions.UpdateAsync(imported with { Description = "Edited" });
        _context.ChangeTracker.Clear();

        var edited = (await _transactions.FetchByIdAsync(imported.Id)).Value!;
        Assert.Equal("Edited", edited.Description);
        Assert.True(edited.IsEdited);
        Assert.True(edited.IsImported);
        Assert.Equal(imported.ImportedAt, edited.ImportedAt);
    }
}
