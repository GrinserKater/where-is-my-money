using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>An import that creates accounts stores them with everything else in one save, all or nothing; it can tell what was imported before.</summary>
public class DebitAndCreditImportRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;
    private readonly TransactionImportRepository _repository;

    private readonly Guid _oldAccountId = Guid.CreateVersion7();

    public DebitAndCreditImportRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionImportRepository(_context);

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = _oldAccountId, Name = "Old", CurrencyCode = "EUR", SortOrder = 0 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static AccountEntity Account(string externalId, string name = "New") => new()
    {
        Id = Guid.CreateVersion7(), Name = name, CurrencyCode = "EUR", SortOrder = 1,
        ExternalSource = ExternalSources.DebitAndCredit, ExternalId = externalId,
    };

    private static TransactionEntity Tx(Guid accountId, string? externalId, string source = ExternalSources.DebitAndCredit)
    {
        var date = new DateTimeOffset(2026, 3, 14, 10, 0, 0, TimeSpan.Zero);
        return new TransactionEntity
        {
            Id = Guid.CreateVersion7(), AccountId = accountId, Type = "Expense", Amount = 5m, ConvertedAmount = 5m,
            CurrencyCode = "EUR", AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
            TransactionDate = date, TransactionDateTicks = date.UtcTicks, CreatedAt = date, UpdatedAt = date,
            IsImported = true, ExternalSource = externalId is null ? null : source, ExternalId = externalId,
        };
    }

    private (int Accounts, int Transactions) Counts()
    {
        _context.ChangeTracker.Clear();
        return (_context.Accounts.Count(), _context.Transactions.Count());
    }

    // ── Saving ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SaveAsync_StoresTheNewAccountsAndTheirTransactionsTogether()
    {
        var account = Account("acc-1");

        var result = await _repository.SaveAsync([account], [], [], [], [Tx(account.Id, "tx-1"), Tx(_oldAccountId, "tx-2")]);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal((2, 2), Counts());
        var stored = _context.Accounts.AsNoTracking().Single(a => a.Id == account.Id);
        Assert.Equal((ExternalSources.DebitAndCredit, "acc-1"), (stored.ExternalSource, stored.ExternalId));
    }

    [Fact]
    public async Task SaveAsync_StoresNothing_WhenAnExternalIdOfATransactionIsThereAlready()
    {
        _context.Add(Tx(_oldAccountId, "tx-1"));
        _context.SaveChanges();
        var account = Account("acc-1");

        var result = await _repository.SaveAsync([account], [], [], [], [Tx(account.Id, "tx-2"), Tx(account.Id, "tx-1")]);

        Assert.False(result.IsSuccess);
        Assert.Equal((1, 1), Counts());   // neither the account nor the first transaction stays
    }

    [Fact]
    public async Task AfterAFailedSave_TheRepositoryCanSaveAgain_WithoutTheEntitiesOfTheFailedOne()
    {
        _context.Add(Tx(_oldAccountId, "tx-1"));
        _context.SaveChanges();
        var failed = Account("failed");
        Assert.False((await _repository.SaveAsync([failed], [], [], [], [Tx(failed.Id, "tx-1")])).IsSuccess);

        var good   = Account("good");
        var result = await _repository.SaveAsync([good], [], [], [], [Tx(good.Id, "tx-good")]);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal((2, 2), Counts());   // the old account and the good one; the failed one is not stored by the second save
    }

    [Fact]
    public async Task SaveAsync_StoresNothing_WhenAnExternalIdOfAnAccountIsThereAlready()
    {
        _context.Add(Account("acc-1", "Existing"));
        _context.SaveChanges();
        var duplicate = Account("acc-1", "Duplicate");

        var result = await _repository.SaveAsync([duplicate], [], [], [], [Tx(duplicate.Id, "tx-1")]);

        Assert.False(result.IsSuccess);
        Assert.Equal((2, 0), Counts());
    }

    [Fact]
    public async Task SaveAsync_StoresTheCategoriesCounterpartiesAndTagsWithTheAccounts()
    {
        var account  = Account("acc-1");
        var category = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Food" };
        var shop     = new CounterpartyEntity { Id = Guid.CreateVersion7(), Name = "Shop", Kind = "Payee" };
        var tag      = new TagEntity { Id = Guid.CreateVersion7(), Name = "home" };
        var tx       = Tx(account.Id, "tx-1");
        tx.CategoryId = category.Id;
        tx.CounterpartyId = shop.Id;
        tx.TransactionTags = [new TransactionTagEntity { TransactionId = tx.Id, TagId = tag.Id }];

        var result = await _repository.SaveAsync([account], [category], [shop], [tag], [tx]);

        Assert.True(result.IsSuccess, result.Error?.Message);
        _context.ChangeTracker.Clear();
        Assert.Equal((1, 1, 1, 1), (_context.Categories.Count(), _context.Counterparties.Count(), _context.Tags.Count(), _context.Set<TransactionTagEntity>().Count()));
    }

    // ── What was imported before ────────────────────────────────────────────────

    [Fact]
    public async Task FetchImportedIdsAsync_ReturnsTheIdsOfTheSource_AndNoOthers()
    {
        _context.AddRange(
            Tx(_oldAccountId, "mine-1"), Tx(_oldAccountId, "mine-2"),
            Tx(_oldAccountId, "other-1", source: "Other"),
            Tx(_oldAccountId, null));
        _context.SaveChanges();

        var result = await _repository.FetchImportedIdsAsync(ExternalSources.DebitAndCredit);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(["mine-1", "mine-2"], result.Value!.OrderBy(i => i));
    }

    [Fact]
    public async Task FetchImportedIdsAsync_LeavesOutARowOfTheSourceThatHasNoId()
    {
        _context.AddRange(Tx(_oldAccountId, "mine"), new TransactionEntity
        {
            Id = Guid.CreateVersion7(), AccountId = _oldAccountId, Type = "Expense", Amount = 1m, ConvertedAmount = 1m,
            CurrencyCode = "EUR", AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
            TransactionDate = DateTimeOffset.UtcNow, TransactionDateTicks = DateTimeOffset.UtcNow.UtcTicks,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
            ExternalSource = ExternalSources.DebitAndCredit, ExternalId = null,
        });
        _context.SaveChanges();

        var result = await _repository.FetchImportedIdsAsync(ExternalSources.DebitAndCredit);

        Assert.Equal(["mine"], result.Value!);
    }

    [Fact]
    public async Task FetchImportedIdsAsync_ReturnsNothing_WhenNothingWasImported()
    {
        var result = await _repository.FetchImportedIdsAsync(ExternalSources.DebitAndCredit);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }
}
