using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.Services;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>In-memory SQLite database with real agents, seeded with one currency and two accounts ("Main" and "Savings").</summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    public AppDbContext        Context        { get; }
    public Guid                AccountId      { get; } = Guid.CreateVersion7();
    public Guid                SecondAccountId { get; } = Guid.CreateVersion7();
    public ITransactionAgent   Transactions   { get; }
    public ICategoryAgent      Categories     { get; }
    public ICounterpartyAgent  Counterparties { get; }
    public ITagAgent           Tags           { get; }
    public ITransactionImportAgent Import     { get; }
    public IReportAgent        Reports        { get; }

    public TestDatabase()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        Context = new AppDbContext(options);
        Context.Database.EnsureCreated();

        Transactions   = new TransactionAgent(new TransactionRepository(Context));
        Categories     = new CategoryAgent(new CategoryRepository(Context), Transactions);
        Counterparties = new CounterpartyAgent(new CounterpartyRepository(Context), Transactions);
        Tags           = new TagAgent(new TagRepository(Context), Transactions);
        Reports        = new ReportAgent(new TransactionRepository(Context), new CategoryRepository(Context), new CounterpartyRepository(Context), TimeProvider.System);
        Import         = new TransactionImportAgent(
            new TransactionImportRepository(Context),
            new AccountAgent(new AccountRepository(Context)),
            new CurrencyAgent(new CurrencyRepository(Context)),
            Categories, Counterparties, Tags);

        Context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = AccountId, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity  { Id = SecondAccountId, Name = "Savings", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1 });
        Context.SaveChanges();
        Context.ChangeTracker.Clear();
    }

    /// <summary>The main view model on this database; the file picker answers what the test says (nothing by default).</summary>
    public MainViewModel CreateMainViewModel(
        IFilePicker? picker = null, ITransactionImportAgent? import = null,
        IDebitAndCreditImportAgent? debitAndCredit = null, IFileRevealer? revealer = null, IAccountAgent? accounts = null,
        IReportAgent? reports = null, TimeProvider? time = null) => new(
        accounts ?? new AccountAgent(new AccountRepository(Context)),
        new AccountGroupAgent(new AccountGroupRepository(Context)),
        new CurrencyAgent(new CurrencyRepository(Context)),
        Transactions, Categories, Counterparties, Tags, reports ?? Reports, import ?? Import,
        debitAndCredit ?? CreateDebitAndCreditAgent(Path.Combine(Path.GetTempPath(), "wimm-no-home"), Path.Combine(Path.GetTempPath(), "wimm-no-logs")),
        picker ?? new FakeFilePicker(), revealer ?? new FakeFileRevealer(), time ?? TimeProvider.System);

    /// <summary>The agent of the import from Debit&amp;Credit on this database; the home folder is where it looks for the live database.</summary>
    public DebitAndCreditImportAgent CreateDebitAndCreditAgent(string homeFolder, string logFolder, TimeProvider? time = null) => new(
        new DebitAndCreditLocator(homeFolder), new DebitAndCreditReader(), new TransactionImportRepository(Context),
        new AccountAgent(new AccountRepository(Context)), new CurrencyAgent(new CurrencyRepository(Context)),
        Categories, Counterparties, Tags,
        new DebitAndCreditImportLog(logFolder, time ?? TimeProvider.System), time ?? TimeProvider.System);

    public async Task<Counterparty> AddCounterpartyAsync(string name, CounterpartyKind kind = CounterpartyKind.Payee, bool isArchived = false)
    {
        var item = new Counterparty { Id = Guid.CreateVersion7(), Name = name, Kind = kind, IsArchived = isArchived };
        Assert.True((await Counterparties.AddAsync(item)).IsSuccess);
        Context.ChangeTracker.Clear();
        return item;
    }

    public async Task<Tag> AddTagAsync(string name, bool isArchived = false)
    {
        var item = new Tag { Id = Guid.CreateVersion7(), Name = name, IsArchived = isArchived };
        Assert.True((await Tags.AddAsync(item)).IsSuccess);
        Context.ChangeTracker.Clear();
        return item;
    }

    public async Task<Category> AddCategoryAsync(string name, Guid? parentId = null, bool isArchived = false)
    {
        var item = new Category { Id = Guid.CreateVersion7(), Name = name, ParentId = parentId, IsArchived = isArchived };
        Assert.True((await Categories.AddAsync(item)).IsSuccess);
        Context.ChangeTracker.Clear();
        return item;
    }

    public Task AddTransactionAsync(Guid? counterpartyId = null, Guid? categoryId = null, params Guid[] tagIds) =>
        AddAsync(TransactionType.Expense, counterpartyId, categoryId, tagIds);

    /// <summary>An income of 10 EUR on the first account.</summary>
    public Task AddIncomeAsync(Guid? counterpartyId = null, Guid? categoryId = null) =>
        AddAsync(TransactionType.Income, counterpartyId, categoryId, []);

    private async Task AddAsync(TransactionType type, Guid? counterpartyId, Guid? categoryId, Guid[] tagIds)
    {
        var date = DateTimeOffset.UtcNow;
        var result = await Transactions.AddAsync(new Transaction
        {
            Id                  = Guid.CreateVersion7(),
            AccountId           = AccountId,
            Type                = type,
            Amount              = 10m,
            ConvertedAmount     = 10m,
            Currency            = new Currency { Code = "EUR", Name = "Euro" },
            AccountCurrencyCode = "EUR",
            ExchangeRate        = 1m,
            CounterpartyId      = counterpartyId,
            CategoryId          = categoryId,
            TagIds              = tagIds,
            TransactionDate     = date,
            IsDebit             = type == TransactionType.Expense,
            CreatedAt           = date,
            UpdatedAt           = date,
        });
        Assert.True(result.IsSuccess);
        Context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        Context.Dispose();
        _connection.Dispose();
    }
}
