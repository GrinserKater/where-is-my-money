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

    private static Category BuildCategory(string name = "Food", Guid? parentId = null) => new()
    {
        Id       = Guid.CreateVersion7(),
        Name     = name,
        ParentId = parentId,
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
    public async Task DeleteAsync_ClearsCategoryFromTransactions_BeforeDeleting()
    {
        var category = BuildCategory();
        await _agent.AddAsync(category);
        _context.ChangeTracker.Clear();

        await _transactionAgent.AddAsync(BuildTransaction(categoryId: category.Id));
        await _transactionAgent.AddAsync(BuildTransaction(categoryId: category.Id));
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(category);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<CategoryEntity>().CountAsync());
        var txs = await _context.Set<TransactionEntity>().ToListAsync();
        Assert.Equal(2, txs.Count);
        Assert.All(txs, t => Assert.Null(t.CategoryId));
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
