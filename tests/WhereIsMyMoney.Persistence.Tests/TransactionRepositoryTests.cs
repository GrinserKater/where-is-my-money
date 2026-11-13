using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

public class TransactionRepositoryTests : IDisposable
{
    private readonly SqliteConnection    _connection;
    private readonly AppDbContext        _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _accountId      = Guid.CreateVersion7();
    private readonly Guid _otherAccountId = Guid.CreateVersion7();

    public TransactionRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context    = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = _accountId,      Name = "Main",  CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity  { Id = _otherAccountId, Name = "Other", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private TransactionEntity BuildTransaction(Guid? accountId = null, DateTimeOffset? date = null)
    {
        var txDate = date ?? DateTimeOffset.UtcNow;
        return new()
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = accountId ?? _accountId,
            Type                 = "Income",
            Amount               = 100m,
            ConvertedAmount      = 100m,
            CurrencyCode         = "EUR",
            AccountCurrencyCode  = "EUR",
            ExchangeRate         = 1m,
            TransactionDate      = txDate,
            TransactionDateTicks = txDate.UtcTicks,
            IsDebit              = false,
            CreatedAt            = DateTimeOffset.UtcNow,
            UpdatedAt            = DateTimeOffset.UtcNow,
        };
    }

    [Fact]
    public async Task FetchByAccountAsync_ReturnsEmpty_WhenNoTransactions()
    {
        var result = await _repository.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchByAccountAsync_ReturnsTransactionsForAccount()
    {
        _context.Add(BuildTransaction());
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!);
    }

    [Fact]
    public async Task FetchByAccountAsync_DoesNotReturnTransactionsOfOtherAccounts()
    {
        _context.Add(BuildTransaction(accountId: _otherAccountId));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchByAccountAsync_ReturnsSortedByTransactionDateDescending()
    {
        _context.AddRange(
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-2)),
            BuildTransaction(date: DateTimeOffset.UtcNow));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        var items = result.Value!;
        Assert.Equal(2, items.Count);
        Assert.True(items[0].TransactionDate >= items[1].TransactionDate);
    }

    [Fact]
    public async Task FetchByAccountAsync_IncludesCurrency()
    {
        _context.Add(BuildTransaction());
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        var fetched = Assert.Single(result.Value!);
        Assert.NotNull(fetched.Currency);
        Assert.Equal("EUR", fetched.Currency.Code);
    }

    [Fact]
    public async Task FetchByIdWithCurrencyAsync_ReturnsTransaction_WhenExists()
    {
        var tx = BuildTransaction();
        _context.Add(tx);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchByIdWithCurrencyAsync(tx.Id);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(tx.Id, result.Value.Id);
        Assert.NotNull(result.Value.Currency);
    }

    [Fact]
    public async Task FetchByIdWithCurrencyAsync_ReturnsNull_WhenNotExists()
    {
        var result = await _repository.FetchByIdWithCurrencyAsync(Guid.NewGuid());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task AddAsync_PersistsTransaction()
    {
        var result = await _repository.AddAsync(BuildTransaction());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await _context.Set<TransactionEntity>().CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_UpdatesTransaction()
    {
        var tx = BuildTransaction();
        _context.Add(tx);
        await _context.SaveChangesAsync();

        tx.Description = "Updated";
        var result = await _repository.UpdateAsync(tx);

        Assert.True(result.IsSuccess);
        var updated = await _context.Set<TransactionEntity>().FindAsync(tx.Id);
        Assert.Equal("Updated", updated!.Description);
    }

    [Fact]
    public async Task DeleteAsync_RemovesTransaction()
    {
        var tx = BuildTransaction();
        _context.Add(tx);
        await _context.SaveChangesAsync();

        var result = await _repository.DeleteAsync(tx);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<TransactionEntity>().CountAsync());
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_ReturnsCorrectPage()
    {
        _context.AddRange(
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-4)),
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-3)),
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-2)),
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-1)),
            BuildTransaction(date: DateTimeOffset.UtcNow));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchPagedByAccountAsync(_accountId, skip: 1, take: 2);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_ReturnsSortedByTransactionDateDescending()
    {
        _context.AddRange(
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-2)),
            BuildTransaction(date: DateTimeOffset.UtcNow),
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-1)));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchPagedByAccountAsync(_accountId, skip: 0, take: 3);

        Assert.True(result.IsSuccess);
        var items = result.Value!;
        Assert.Equal(3, items.Count);
        Assert.True(items[0].TransactionDate >= items[1].TransactionDate);
        Assert.True(items[1].TransactionDate >= items[2].TransactionDate);
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_ReturnsEmpty_WhenSkipExceedsCount()
    {
        _context.AddRange(BuildTransaction(), BuildTransaction());
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchPagedByAccountAsync(_accountId, skip: 10, take: 5);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_IncludesCurrency()
    {
        _context.Add(BuildTransaction());
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchPagedByAccountAsync(_accountId, skip: 0, take: 10);

        Assert.True(result.IsSuccess);
        var fetched = Assert.Single(result.Value!);
        Assert.NotNull(fetched.Currency);
        Assert.Equal("EUR", fetched.Currency.Code);
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_SortingIsConsistentAcrossPages()
    {
        _context.AddRange(
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-5)),
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-4)),
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-3)),
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-2)),
            BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-1)),
            BuildTransaction(date: DateTimeOffset.UtcNow));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var page1 = await _repository.FetchPagedByAccountAsync(_accountId, skip: 0, take: 3);
        var page2 = await _repository.FetchPagedByAccountAsync(_accountId, skip: 3, take: 3);

        Assert.True(page1.IsSuccess);
        Assert.True(page2.IsSuccess);
        Assert.Equal(3, page1.Value!.Count);
        Assert.Equal(3, page2.Value!.Count);
        Assert.True(page1.Value.Last().TransactionDate > page2.Value.First().TransactionDate);
    }

    [Fact]
    public async Task FetchByAccountAsync_IncludesCategory_WhenSet()
    {
        var category = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Food" };
        _context.Add(category);
        await _context.SaveChangesAsync();

        var tx = BuildTransaction();
        tx.CategoryId = category.Id;
        _context.Add(tx);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        var fetched = Assert.Single(result.Value!);
        Assert.NotNull(fetched.Category);
        Assert.Equal(category.Id, fetched.Category!.Id);
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_IncludesCategory_WhenSet()
    {
        var category = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Food" };
        _context.Add(category);
        await _context.SaveChangesAsync();

        var tx = BuildTransaction();
        tx.CategoryId = category.Id;
        _context.Add(tx);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchPagedByAccountAsync(_accountId, skip: 0, take: 10);

        Assert.True(result.IsSuccess);
        var fetched = Assert.Single(result.Value!);
        Assert.NotNull(fetched.Category);
        Assert.Equal(category.Id, fetched.Category!.Id);
    }

    [Fact]
    public async Task FetchByIdWithCurrencyAsync_IncludesCategory_WhenSet()
    {
        var category = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Food" };
        _context.Add(category);
        await _context.SaveChangesAsync();

        var tx = BuildTransaction();
        tx.CategoryId = category.Id;
        _context.Add(tx);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchByIdWithCurrencyAsync(tx.Id);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value!.Category);
        Assert.Equal(category.Id, result.Value!.Category!.Id);
    }

    [Fact]
    public async Task CountByCategoryAsync_ReturnsZero_WhenNoneAssigned()
    {
        var result = await _repository.CountByCategoryAsync(Guid.CreateVersion7());

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
    }

    [Fact]
    public async Task CountByCategoryAsync_ReturnsCorrectCount()
    {
        var category = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Food" };
        _context.Add(category);
        await _context.SaveChangesAsync();

        var tx1 = BuildTransaction(); tx1.CategoryId = category.Id;
        var tx2 = BuildTransaction(); tx2.CategoryId = category.Id;
        var tx3 = BuildTransaction();
        _context.AddRange(tx1, tx2, tx3);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.CountByCategoryAsync(category.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value);
    }

    [Fact]
    public async Task ClearCategoryAsync_NullsOutCategoryId_OnAllMatchingTransactions()
    {
        var category = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Food" };
        _context.Add(category);
        await _context.SaveChangesAsync();

        var tx1 = BuildTransaction(); tx1.CategoryId = category.Id;
        var tx2 = BuildTransaction(); tx2.CategoryId = category.Id;
        _context.AddRange(tx1, tx2);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.ClearCategoryAsync(category.Id);

        Assert.True(result.IsSuccess);
        var txs = await _context.Set<TransactionEntity>().ToListAsync();
        Assert.All(txs, t => Assert.Null(t.CategoryId));
    }

    [Fact]
    public async Task ClearCategoryAsync_DoesNotAffectOtherTransactions()
    {
        var category1 = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Food" };
        var category2 = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Transport" };
        _context.AddRange(category1, category2);
        await _context.SaveChangesAsync();

        var tx1 = BuildTransaction(); tx1.CategoryId = category1.Id;
        var tx2 = BuildTransaction(); tx2.CategoryId = category2.Id;
        _context.AddRange(tx1, tx2);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        await _repository.ClearCategoryAsync(category1.Id);

        var t1 = await _context.Set<TransactionEntity>().FindAsync(tx1.Id);
        var t2 = await _context.Set<TransactionEntity>().FindAsync(tx2.Id);
        Assert.Null(t1!.CategoryId);
        Assert.Equal(category2.Id, t2!.CategoryId);
    }

    [Fact]
    public async Task AddAsync_Fails_WhenTypeIsInvalid()
    {
        var entity = BuildTransaction();
        entity.Type = "MyCoolType";

        var result = await _repository.AddAsync(entity);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, await _context.Set<TransactionEntity>().CountAsync());
    }

    [Fact]
    public async Task DeleteAccount_CascadesToTransactions()
    {
        _context.Add(BuildTransaction());
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var account = await _context.Set<AccountEntity>().FindAsync(_accountId);
        _context.Remove(account!);
        await _context.SaveChangesAsync();

        Assert.Equal(0, await _context.Set<TransactionEntity>().CountAsync());
    }
}
