using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

public class CategoryRepositoryTests : IDisposable
{
    private readonly SqliteConnection   _connection;
    private readonly AppDbContext       _context;
    private readonly CategoryRepository _repository;

    public CategoryRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context    = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _repository = new CategoryRepository(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static CategoryEntity BuildCategory(string name = "Food", Guid? parentId = null, bool isArchived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        ParentId   = parentId,
        IsArchived = isArchived,
    };

    [Fact]
    public async Task FetchAllAsync_ReturnsEmpty_WhenNoCategories()
    {
        var result = await _repository.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchAllAsync_ReturnsAllCategories()
    {
        _context.AddRange(BuildCategory("Food"), BuildCategory("Transport"));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
    }

    [Fact]
    public async Task AddAsync_PersistsCategory()
    {
        var result = await _repository.AddAsync(BuildCategory());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await _context.Set<CategoryEntity>().CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_UpdatesName()
    {
        var category = BuildCategory("Food");
        _context.Add(category);
        await _context.SaveChangesAsync();

        category.Name = "Groceries";
        var result = await _repository.UpdateAsync(category);

        Assert.True(result.IsSuccess);
        var updated = await _context.Set<CategoryEntity>().FindAsync(category.Id);
        Assert.Equal("Groceries", updated!.Name);
    }

    [Fact]
    public async Task FetchAllAsync_ReturnsIsArchivedFlag()
    {
        _context.AddRange(BuildCategory("Food"), BuildCategory("Old", isArchived: true));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.Single(c => c.Name == "Food").IsArchived);
        Assert.True(result.Value!.Single(c => c.Name == "Old").IsArchived);
    }

    [Fact]
    public async Task UpdateAsync_PersistsParentAndArchivedFlag()
    {
        var parent   = BuildCategory("Food");
        var category = BuildCategory("Groceries");
        _context.AddRange(parent, category);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        category.ParentId   = parent.Id;
        category.IsArchived = true;
        var result = await _repository.UpdateAsync(category);

        Assert.True(result.IsSuccess);
        _context.ChangeTracker.Clear();
        var stored = await _context.Set<CategoryEntity>().SingleAsync(c => c.Id == category.Id);
        Assert.Equal(parent.Id, stored.ParentId);
        Assert.True(stored.IsArchived);
    }

    [Fact]
    public async Task DeleteAsync_RemovesCategory()
    {
        var category = BuildCategory();
        _context.Add(category);
        await _context.SaveChangesAsync();

        var result = await _repository.DeleteAsync(category);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<CategoryEntity>().CountAsync());
    }

    [Fact]
    public async Task HasChildrenAsync_ReturnsFalse_WhenNoChildren()
    {
        var parent = BuildCategory("Food");
        _context.Add(parent);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.HasChildrenAsync(parent.Id);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task HasChildrenAsync_ReturnsTrue_WhenHasChild()
    {
        var parent = BuildCategory("Food");
        _context.Add(parent);
        await _context.SaveChangesAsync();

        var child = BuildCategory("Groceries", parentId: parent.Id);
        _context.Add(child);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.HasChildrenAsync(parent.Id);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task HasChildrenAsync_ReturnsFalse_ForLeafWithSiblings()
    {
        var parent = BuildCategory("Food");
        _context.Add(parent);
        await _context.SaveChangesAsync();

        var child1 = BuildCategory("Groceries",  parentId: parent.Id);
        var child2 = BuildCategory("Restaurants", parentId: parent.Id);
        _context.AddRange(child1, child2);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.HasChildrenAsync(child1.Id);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task HasActiveChildrenAsync_ReturnsFalse_WhenNoChildren()
    {
        var parent = BuildCategory("Food");
        _context.Add(parent);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.HasActiveChildrenAsync(parent.Id);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task HasActiveChildrenAsync_ReturnsTrue_WhenHasActiveChild()
    {
        var parent = BuildCategory("Food");
        _context.Add(parent);
        await _context.SaveChangesAsync();

        _context.Add(BuildCategory("Groceries", parentId: parent.Id));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.HasActiveChildrenAsync(parent.Id);

        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task HasActiveChildrenAsync_ReturnsFalse_WhenOnlyArchivedChildren()
    {
        var parent = BuildCategory("Food");
        _context.Add(parent);
        await _context.SaveChangesAsync();

        _context.Add(BuildCategory("Groceries", parentId: parent.Id, isArchived: true));
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.HasActiveChildrenAsync(parent.Id);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task DeleteAsync_Fails_WhenTransactionReferences_FkRestrict()
    {
        var currency  = new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" };
        var accountId = Guid.CreateVersion7();
        var account   = new AccountEntity { Id = accountId, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 };
        var category  = BuildCategory();
        _context.AddRange(currency, account, category);
        await _context.SaveChangesAsync();

        var txDate = DateTimeOffset.UtcNow;
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = accountId,
            Type                 = "Income",
            Amount               = 100m,
            ConvertedAmount      = 100m,
            CurrencyCode         = "EUR",
            AccountCurrencyCode  = "EUR",
            ExchangeRate         = 1m,
            CategoryId           = category.Id,
            TransactionDate      = txDate,
            TransactionDateTicks = txDate.UtcTicks,
            IsDebit              = false,
            CreatedAt            = DateTimeOffset.UtcNow,
            UpdatedAt            = DateTimeOffset.UtcNow,
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.DeleteAsync(category);

        Assert.False(result.IsSuccess);
        Assert.Equal(1, await _context.Set<CategoryEntity>().CountAsync());
    }
}
