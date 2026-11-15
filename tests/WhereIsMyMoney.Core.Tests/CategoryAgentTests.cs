using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

public class CategoryAgentTests : IDisposable
{
    private readonly SqliteConnection  _connection;
    private readonly AppDbContext      _context;
    private readonly ICategoryAgent    _agent;
    private readonly ITransactionAgent _transactionAgent;

    private readonly Guid _accountId = Guid.CreateVersion7();

    public CategoryAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();

        _transactionAgent = new TransactionAgent(new TransactionRepository(_context));
        _agent            = new CategoryAgent(new CategoryRepository(_context), _transactionAgent);

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = _accountId, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static Category BuildCategory(string name = "Food", Guid? parentId = null, bool isArchived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        ParentId   = parentId,
        IsArchived = isArchived,
    };

    private Transaction BuildTransaction(Guid? categoryId = null)
    {
        var date = DateTimeOffset.UtcNow;
        return new()
        {
            Id                  = Guid.CreateVersion7(),
            AccountId           = _accountId,
            Type                = TransactionType.Income,
            Amount              = 100m,
            ConvertedAmount     = 100m,
            Currency            = new Currency { Code = "EUR", Name = "Euro" },
            AccountCurrencyCode = "EUR",
            ExchangeRate        = 1m,
            CategoryId          = categoryId,
            TransactionDate     = date,
            IsDebit             = false,
            CreatedAt           = date,
            UpdatedAt           = date,
        };
    }

    [Fact]
    public async Task FetchAllAsync_ReturnsEmpty_WhenNoCategories()
    {
        var result = await _agent.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchAllAsync_ReturnsMappedCategories()
    {
        await _agent.AddAsync(BuildCategory("Food"));
        await _agent.AddAsync(BuildCategory("Transport"));
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Contains(result.Value!, c => c.Name == "Food");
        Assert.Contains(result.Value!, c => c.Name == "Transport");
    }

    [Fact]
    public async Task FetchAllAsync_PreservesParentId()
    {
        var parent = BuildCategory("Food");
        var child  = BuildCategory("Groceries", parentId: parent.Id);
        await _agent.AddAsync(parent);
        await _agent.AddAsync(child);
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchAllAsync();

        Assert.True(result.IsSuccess);
        var fetched = result.Value!.Single(c => c.Name == "Groceries");
        Assert.Equal(parent.Id, fetched.ParentId);
    }

    [Fact]
    public async Task AddAsync_PersistsCategory()
    {
        var result = await _agent.AddAsync(BuildCategory());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await _context.Set<CategoryEntity>().CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_UpdatesName()
    {
        var category = BuildCategory("Food");
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(category with { Name = "Groceries" });

        Assert.True(result.IsSuccess);
        var entity = await _context.Set<CategoryEntity>().FindAsync(category.Id);
        Assert.Equal("Groceries", entity!.Name);
    }

    [Fact]
    public async Task UpdateAsync_MovesCategoryUnderParent()
    {
        var parent   = BuildCategory("Food");
        var category = BuildCategory("Groceries");
        await _agent.AddAsync(parent);
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(category with { ParentId = parent.Id });

        Assert.True(result.IsSuccess);
        Assert.Equal(parent.Id, (await _context.Set<CategoryEntity>().FindAsync(category.Id))!.ParentId);
    }

    [Fact]
    public async Task UpdateAsync_PromotesSubcategoryToRoot()
    {
        var parent = BuildCategory("Food");
        var child  = BuildCategory("Groceries", parentId: parent.Id);
        await _agent.AddAsync(parent);
        await _agent.AddAsync(child);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(child with { ParentId = null });

        Assert.True(result.IsSuccess);
        Assert.Null((await _context.Set<CategoryEntity>().FindAsync(child.Id))!.ParentId);
    }

    [Fact]
    public async Task UpdateAsync_RenamesSubcategory_KeepingParent()
    {
        var parent = BuildCategory("Food");
        var child  = BuildCategory("Groceries", parentId: parent.Id);
        await _agent.AddAsync(parent);
        await _agent.AddAsync(child);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(child with { Name = "Supermarket" });

        Assert.True(result.IsSuccess);
        var entity = await _context.Set<CategoryEntity>().FindAsync(child.Id);
        Assert.Equal("Supermarket", entity!.Name);
        Assert.Equal(parent.Id, entity.ParentId);
    }

    [Fact]
    public async Task UpdateAsync_Fails_WhenCategoryHasChildrenAndGetsParent()
    {
        var other  = BuildCategory("Transport");
        var parent = BuildCategory("Food");
        var child  = BuildCategory("Groceries", parentId: parent.Id);
        await _agent.AddAsync(other);
        await _agent.AddAsync(parent);
        await _agent.AddAsync(child);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(parent with { ParentId = other.Id });

        Assert.False(result.IsSuccess);
        Assert.Null((await _context.Set<CategoryEntity>().FindAsync(parent.Id))!.ParentId);
    }

    [Fact]
    public async Task UpdateAsync_Fails_WhenNewParentIsSubcategory()
    {
        var root     = BuildCategory("Food");
        var child    = BuildCategory("Groceries", parentId: root.Id);
        var category = BuildCategory("Snacks");
        await _agent.AddAsync(root);
        await _agent.AddAsync(child);
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(category with { ParentId = child.Id });

        Assert.False(result.IsSuccess);
        Assert.Null((await _context.Set<CategoryEntity>().FindAsync(category.Id))!.ParentId);
    }

    [Fact]
    public async Task UpdateAsync_Fails_WhenNewParentIsArchived()
    {
        var parent   = BuildCategory("Food", isArchived: true);
        var category = BuildCategory("Groceries");
        await _agent.AddAsync(parent);
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(category with { ParentId = parent.Id });

        Assert.False(result.IsSuccess);
        Assert.Null((await _context.Set<CategoryEntity>().FindAsync(category.Id))!.ParentId);
    }

    [Fact]
    public async Task UpdateAsync_Fails_WhenCategoryIsItsOwnParent()
    {
        var category = BuildCategory("Food");
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(category with { ParentId = category.Id });

        Assert.False(result.IsSuccess);
        Assert.Null((await _context.Set<CategoryEntity>().FindAsync(category.Id))!.ParentId);
    }

    [Fact]
    public async Task DeleteAsync_DeletesCategory_WhenNoChildrenAndNoTransactions()
    {
        var category = BuildCategory();
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(category);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<CategoryEntity>().CountAsync());
    }

    [Fact]
    public async Task DeleteAsync_Fails_WhenCategoryHasChildren()
    {
        var parent = BuildCategory("Food");
        var child  = BuildCategory("Groceries", parentId: parent.Id);
        await _agent.AddAsync(parent);
        await _agent.AddAsync(child);
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(parent);

        Assert.False(result.IsSuccess);
        Assert.Equal(2, await _context.Set<CategoryEntity>().CountAsync());
    }

    [Fact]
    public async Task DeleteAsync_ArchivesCategory_WhenHasTransactions()
    {
        var category = BuildCategory();
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        await _transactionAgent.AddAsync(BuildTransaction(categoryId: category.Id));
        await _transactionAgent.AddAsync(BuildTransaction(categoryId: category.Id));
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(category);

        Assert.True(result.IsSuccess);
        var entity = await _context.Set<CategoryEntity>().SingleAsync();
        Assert.True(entity.IsArchived);
        var txs = await _context.Set<TransactionEntity>().ToListAsync();
        Assert.Equal(2, txs.Count);
        Assert.All(txs, t => Assert.Equal(category.Id, t.CategoryId));
    }

    [Fact]
    public async Task DeleteAsync_Archives_WhenOnlyArchivedChildren()
    {
        var parent = BuildCategory("Food");
        var child  = BuildCategory("Groceries", parentId: parent.Id, isArchived: true);
        await _agent.AddAsync(parent);
        await _agent.AddAsync(child);
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(parent);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, await _context.Set<CategoryEntity>().CountAsync());
        Assert.True((await _context.Set<CategoryEntity>().FindAsync(parent.Id))!.IsArchived);
    }

    [Fact]
    public async Task ArchiveAsync_SetsFlag()
    {
        var category = BuildCategory();
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.ArchiveAsync(category);

        Assert.True(result.IsSuccess);
        Assert.True((await _context.Set<CategoryEntity>().FindAsync(category.Id))!.IsArchived);
    }

    [Fact]
    public async Task ArchiveAsync_Fails_WhenActiveChildren()
    {
        var parent = BuildCategory("Food");
        var child  = BuildCategory("Groceries", parentId: parent.Id);
        await _agent.AddAsync(parent);
        await _agent.AddAsync(child);
        _context.ChangeTracker.Clear();

        var result = await _agent.ArchiveAsync(parent);

        Assert.False(result.IsSuccess);
        Assert.False((await _context.Set<CategoryEntity>().FindAsync(parent.Id))!.IsArchived);
    }

    [Fact]
    public async Task UnarchiveAsync_ClearsFlag()
    {
        var category = BuildCategory(isArchived: true);
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.UnarchiveAsync(category);

        Assert.True(result.IsSuccess);
        Assert.False((await _context.Set<CategoryEntity>().FindAsync(category.Id))!.IsArchived);
    }

    [Fact]
    public async Task UnarchiveAsync_Fails_WhenParentArchived()
    {
        var parent = BuildCategory("Food", isArchived: true);
        var child  = BuildCategory("Groceries", parentId: parent.Id, isArchived: true);
        await _agent.AddAsync(parent);
        await _agent.AddAsync(child);
        _context.ChangeTracker.Clear();

        var result = await _agent.UnarchiveAsync(child);

        Assert.False(result.IsSuccess);
        Assert.True((await _context.Set<CategoryEntity>().FindAsync(child.Id))!.IsArchived);
    }

    [Fact]
    public async Task FetchAllAsync_PreservesIsArchived()
    {
        await _agent.AddAsync(BuildCategory("Old", isArchived: true));
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.True(result.Value!.Single().IsArchived);
    }

    [Fact]
    public async Task FetchTransactionCountsAsync_ReturnsCountsPerCategory_IgnoringUncategorized()
    {
        var food = BuildCategory("Food");
        var fuel = BuildCategory("Fuel");
        await _agent.AddAsync(food);
        await _agent.AddAsync(fuel);
        _context.ChangeTracker.Clear();

        await _transactionAgent.AddAsync(BuildTransaction(categoryId: food.Id));
        await _transactionAgent.AddAsync(BuildTransaction(categoryId: food.Id));
        await _transactionAgent.AddAsync(BuildTransaction(categoryId: fuel.Id));
        await _transactionAgent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchTransactionCountsAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal(2, result.Value![food.Id]);
        Assert.Equal(1, result.Value![fuel.Id]);
    }

    [Fact]
    public async Task CountTransactionsAsync_ReturnsZero_WhenNoneAssigned()
    {
        var category = BuildCategory();
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        var result = await _agent.CountTransactionsAsync(category.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value);
    }

    [Fact]
    public async Task CountTransactionsAsync_ReturnsCorrectCount()
    {
        var category = BuildCategory();
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        await _transactionAgent.AddAsync(BuildTransaction(categoryId: category.Id));
        await _transactionAgent.AddAsync(BuildTransaction(categoryId: category.Id));
        await _transactionAgent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var result = await _agent.CountTransactionsAsync(category.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value);
    }
}
