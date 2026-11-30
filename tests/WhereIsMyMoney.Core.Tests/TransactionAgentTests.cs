using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

public class TransactionAgentTests : IDisposable
{
    private readonly SqliteConnection    _connection;
    private readonly AppDbContext        _context;
    private readonly ITransactionAgent   _agent;

    private readonly Guid _accountId      = Guid.CreateVersion7();
    private readonly Guid _otherAccountId = Guid.CreateVersion7();

    public TransactionAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _agent   = new TransactionAgent(new TransactionRepository(_context));

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new CurrencyEntity { Code = "CHF", Name = "Franc", Symbol = "Fr" },
            new AccountEntity  { Id = _accountId,      Name = "Main",  CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity  { Id = _otherAccountId, Name = "Other", CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 1 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Transaction BuildTransaction(
        TransactionType type      = TransactionType.Income,
        DateTimeOffset? date      = null,
        Guid?           accountId = null,
        Guid?           linkedId  = null,
        bool?           isDebit   = null) => new()
    {
        Id                  = Guid.CreateVersion7(),
        AccountId           = accountId ?? _accountId,
        Type                = type,
        Amount              = 100m,
        ConvertedAmount     = 100m,
        Currency            = new Currency { Code = "EUR", Name = "Euro" },
        AccountCurrencyCode = "EUR",
        ExchangeRate        = 1m,
        TransactionDate     = date ?? DateTimeOffset.UtcNow,
        LinkedTransactionId = linkedId,
        IsDebit             = isDebit ?? (type == TransactionType.Expense),
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    [Fact]
    public async Task FetchByAccountAsync_ReturnsEmpty_WhenNoTransactions()
    {
        var result = await _agent.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchByAccountAsync_ReturnsMappedTransactions()
    {
        await _agent.AddAsync(BuildTransaction(TransactionType.Expense));
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        var tx = Assert.Single(result.Value!);
        Assert.Equal(TransactionType.Expense, tx.Type);
        Assert.Equal("EUR", tx.Currency.Code);
        Assert.Equal(_accountId, tx.AccountId);
    }

    [Fact]
    public async Task FetchByAccountAsync_ReturnsSortedByTransactionDateDescending()
    {
        await _agent.AddAsync(BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-1)));
        await _agent.AddAsync(BuildTransaction(date: DateTimeOffset.UtcNow));
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        var items = result.Value!;
        Assert.Equal(2, items.Count);
        Assert.True(items[0].TransactionDate >= items[1].TransactionDate);
    }

    [Fact]
    public async Task FetchByIdAsync_ReturnsTransaction_WhenExists()
    {
        var tx = BuildTransaction();
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchByIdAsync(tx.Id);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(tx.Id, result.Value.Id);
    }

    [Fact]
    public async Task AddAsync_StoresTheImportInfo_AndItIsFetchedBack()
    {
        var importedAt = new DateTimeOffset(2026, 11, 24, 18, 5, 0, TimeSpan.Zero);
        var tx         = BuildTransaction() with { IsImported = true, ImportedAt = importedAt };
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var fetched = (await _agent.FetchByIdAsync(tx.Id)).Value!;

        Assert.True(fetched.IsImported);
        Assert.Equal(importedAt, fetched.ImportedAt);
    }

    [Fact]
    public async Task AddAsync_LeavesATransaction_NotImportedByDefault()
    {
        var tx = BuildTransaction();
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var fetched = (await _agent.FetchByIdAsync(tx.Id)).Value!;

        Assert.False(fetched.IsImported);
        Assert.Null(fetched.ImportedAt);
    }

    [Fact]
    public async Task UpdateAsync_KeepsTheImportInfo()
    {
        var importedAt = new DateTimeOffset(2026, 11, 24, 18, 5, 0, TimeSpan.Zero);
        var tx         = BuildTransaction() with { IsImported = true, ImportedAt = importedAt };
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        await _agent.UpdateAsync(tx with { Description = "Updated" });
        _context.ChangeTracker.Clear();

        var fetched = (await _agent.FetchByIdAsync(tx.Id)).Value!;
        Assert.True(fetched.IsImported);
        Assert.Equal(importedAt, fetched.ImportedAt);
    }

    [Fact]
    public void TheFieldLimits_AreTheOnesOfTheDatabase()
    {
        Assert.Equal(256, Transaction.MaxDescriptionLength);
        Assert.Equal(512, Transaction.MaxNoteLength);
        Assert.Equal(128, Account.MaxNameLength);
        Assert.Equal(20, Account.MaxIconLength);
        Assert.Equal(100, AccountGroup.MaxNameLength);
        Assert.Equal(128, Category.MaxNameLength);
        Assert.Equal(128, Counterparty.MaxNameLength);
        Assert.Equal(25, Tag.MaxNameLength);
    }

    [Fact]
    public async Task FetchByIdAsync_ReturnsNull_WhenNotExists()
    {
        var result = await _agent.FetchByIdAsync(Guid.NewGuid());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task AddAsync_PersistsTransaction()
    {
        var result = await _agent.AddAsync(BuildTransaction());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await _context.Set<TransactionEntity>().CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_UpdatesTransaction()
    {
        var tx = BuildTransaction();
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(tx with { Description = "Updated" });

        Assert.True(result.IsSuccess);
        var entity = await _context.Set<TransactionEntity>().FindAsync(tx.Id);
        Assert.Equal("Updated", entity!.Description);
    }

    [Fact]
    public async Task UpdateAsync_SetsUpdatedAt()
    {
        var originalUpdatedAt = DateTimeOffset.UtcNow.AddDays(-1);
        var tx = BuildTransaction() with { UpdatedAt = originalUpdatedAt };
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        await _agent.UpdateAsync(tx with { Description = "Updated" });

        var entity = await _context.Set<TransactionEntity>().FindAsync(tx.Id);
        Assert.True(entity!.UpdatedAt > originalUpdatedAt);
    }

    [Fact]
    public async Task DeleteAsync_RemovesSingleTransaction()
    {
        var tx = BuildTransaction();
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(tx);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<TransactionEntity>().CountAsync());
    }

    [Fact]
    public async Task AddTransferAsync_CreatesBothLegs()
    {
        var debitId  = Guid.CreateVersion7();
        var creditId = Guid.CreateVersion7();
        var debit    = BuildTransaction(TransactionType.Transfer, linkedId: creditId, isDebit: true)  with { Id = debitId };
        var credit   = BuildTransaction(TransactionType.Transfer, linkedId: debitId,  accountId: _otherAccountId, isDebit: false) with { Id = creditId };

        var result = await _agent.AddTransferAsync(debit, credit);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, await _context.Set<TransactionEntity>().CountAsync());
        var debitEntity  = await _context.Set<TransactionEntity>().FindAsync(debitId);
        var creditEntity = await _context.Set<TransactionEntity>().FindAsync(creditId);
        Assert.Equal(creditId, debitEntity!.LinkedTransactionId);
        Assert.Equal(debitId,  creditEntity!.LinkedTransactionId);
    }

    [Fact]
    public async Task DeleteAsync_RemovesBothLegs_WhenTransferTransaction()
    {
        var debitId  = Guid.CreateVersion7();
        var creditId = Guid.CreateVersion7();
        var debit    = BuildTransaction(TransactionType.Transfer, linkedId: creditId, isDebit: true)  with { Id = debitId };
        var credit   = BuildTransaction(TransactionType.Transfer, linkedId: debitId,  accountId: _otherAccountId, isDebit: false) with { Id = creditId };
        await _agent.AddTransferAsync(debit, credit);
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(debit);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<TransactionEntity>().CountAsync());
    }

    [Fact]
    public async Task AddAsync_PreservesCategoryIdAndCounterpartyId()
    {
        var categoryId     = Guid.CreateVersion7();
        var counterpartyId = Guid.CreateVersion7();
        _context.Add(new CategoryEntity { Id = categoryId, Name = "Test" });
        _context.Add(new CounterpartyEntity { Id = counterpartyId, Name = "Shop", Kind = "Payee" });
        await _context.SaveChangesAsync();

        var tx = BuildTransaction() with { CategoryId = categoryId, CounterpartyId = counterpartyId };
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchByIdAsync(tx.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(categoryId, result.Value!.CategoryId);
        Assert.Equal(counterpartyId, result.Value.CounterpartyId);
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_ReturnsMappedPage()
    {
        await _agent.AddAsync(BuildTransaction(TransactionType.Expense, date: DateTimeOffset.UtcNow.AddDays(-2)));
        await _agent.AddAsync(BuildTransaction(TransactionType.Income,  date: DateTimeOffset.UtcNow.AddDays(-1)));
        await _agent.AddAsync(BuildTransaction(TransactionType.Expense, date: DateTimeOffset.UtcNow));
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchPagedByAccountAsync(_accountId, skip: 0, take: 2);

        Assert.True(result.IsSuccess);
        var items = result.Value!;
        Assert.Equal(2, items.Count);
        Assert.All(items, tx => Assert.Equal("EUR", tx.Currency.Code));
        Assert.All(items, tx => Assert.Equal(_accountId, tx.AccountId));
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_ReturnsSortedByTransactionDateDescending()
    {
        await _agent.AddAsync(BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-3)));
        await _agent.AddAsync(BuildTransaction(date: DateTimeOffset.UtcNow));
        await _agent.AddAsync(BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-1)));
        await _agent.AddAsync(BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-2)));
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchPagedByAccountAsync(_accountId, skip: 0, take: 4);

        Assert.True(result.IsSuccess);
        var items = result.Value!;
        Assert.Equal(4, items.Count);
        Assert.True(items[0].TransactionDate >= items[1].TransactionDate);
        Assert.True(items[1].TransactionDate >= items[2].TransactionDate);
        Assert.True(items[2].TransactionDate >= items[3].TransactionDate);
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_DoesNotReturnTransactionsOfOtherAccounts()
    {
        await _agent.AddAsync(BuildTransaction(accountId: _otherAccountId));
        await _agent.AddAsync(BuildTransaction(accountId: _otherAccountId));
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchPagedByAccountAsync(_accountId, skip: 0, take: 10);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchPagedByAccountAsync_SortingIsConsistentAcrossPages()
    {
        for (var i = 5; i >= 0; i--)
            await _agent.AddAsync(BuildTransaction(date: DateTimeOffset.UtcNow.AddDays(-i)));
        _context.ChangeTracker.Clear();

        var page1 = await _agent.FetchPagedByAccountAsync(_accountId, skip: 0, take: 3);
        var page2 = await _agent.FetchPagedByAccountAsync(_accountId, skip: 3, take: 3);

        Assert.True(page1.IsSuccess);
        Assert.True(page2.IsSuccess);
        Assert.Equal(3, page1.Value!.Count);
        Assert.Equal(3, page2.Value!.Count);
        Assert.True(page1.Value.Last().TransactionDate > page2.Value.First().TransactionDate);
    }

    [Fact]
    public async Task CountByCategoryAsync_ReturnsZero_WhenNoneAssigned()
    {
        var result = await _agent.CountByCategoryAsync(Guid.CreateVersion7());

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
    }

    [Fact]
    public async Task CountByCategoryAsync_ReturnsCorrectCount()
    {
        var categoryId = Guid.CreateVersion7();
        _context.Add(new CategoryEntity { Id = categoryId, Name = "Food" });
        await _context.SaveChangesAsync();

        await _agent.AddAsync(BuildTransaction() with { CategoryId = categoryId });
        await _agent.AddAsync(BuildTransaction() with { CategoryId = categoryId });
        await _agent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var result = await _agent.CountByCategoryAsync(categoryId);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value);
    }

    [Fact]
    public async Task EnumRoundtrip_PreservesAllTransactionTypes()
    {
        var types = new[]
        {
            TransactionType.Income,
            TransactionType.Expense,
            TransactionType.Transfer,
            TransactionType.BalanceAdjustment,
        };
        foreach (var type in types.Where(t => t != TransactionType.Transfer))
            await _agent.AddAsync(BuildTransaction(type));

        // A transfer is always stored as a pair of legs.
        var debit  = BuildTransaction(TransactionType.Transfer, isDebit: true);
        var credit = BuildTransaction(TransactionType.Transfer, accountId: _otherAccountId, isDebit: false);
        await _agent.AddTransferAsync(debit, credit);
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchByAccountAsync(_accountId);

        Assert.True(result.IsSuccess);
        var returnedTypes = result.Value!.Select(t => t.Type).ToHashSet();
        foreach (var type in types)
            Assert.Contains(type, returnedTypes);
    }
}
