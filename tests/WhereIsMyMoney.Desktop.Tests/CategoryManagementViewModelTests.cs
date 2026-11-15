using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

public class CategoryManagementViewModelTests : IDisposable
{
    private readonly SqliteConnection  _connection;
    private readonly AppDbContext      _context;
    private readonly ICategoryAgent    _categoryAgent;
    private readonly ITransactionAgent _transactionAgent;

    private readonly Guid _accountId = Guid.CreateVersion7();

    public CategoryManagementViewModelTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();

        _transactionAgent = new TransactionAgent(new TransactionRepository(_context));
        _categoryAgent    = new CategoryAgent(new CategoryRepository(_context), _transactionAgent);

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

    private CategoryManagementViewModel CreateVm() => new(_categoryAgent, () => { });

    private async Task<Category> AddCategoryAsync(string name, Guid? parentId = null, bool isArchived = false)
    {
        var category = new Category { Id = Guid.CreateVersion7(), Name = name, ParentId = parentId, IsArchived = isArchived };
        var result   = await _categoryAgent.AddAsync(category);
        Assert.True(result.IsSuccess);
        _context.ChangeTracker.Clear();
        return category;
    }

    private async Task AddTransactionAsync(Guid categoryId)
    {
        var date = DateTimeOffset.UtcNow;
        var result = await _transactionAgent.AddAsync(new Transaction
        {
            Id                  = Guid.CreateVersion7(),
            AccountId           = _accountId,
            Type                = TransactionType.Expense,
            Amount              = 10m,
            ConvertedAmount     = 10m,
            Currency            = new Currency { Code = "EUR", Name = "Euro" },
            AccountCurrencyCode = "EUR",
            ExchangeRate        = 1m,
            CategoryId          = categoryId,
            TransactionDate     = date,
            IsDebit             = true,
            CreatedAt           = date,
            UpdatedAt           = date,
        });
        Assert.True(result.IsSuccess);
        _context.ChangeTracker.Clear();
    }

    private static CategoryRowViewModel Row(CategoryManagementViewModel vm, string name) =>
        vm.Categories.Single(c => c.Name == name);

    private static Task Run(ICommand? command) => ((IAsyncRelayCommand)command!).ExecuteAsync(null);

    private async Task<CategoryEntity> ReloadAsync(Guid id)
    {
        _context.ChangeTracker.Clear();
        return await _context.Set<CategoryEntity>().SingleAsync(c => c.Id == id);
    }

    [Fact]
    public async Task LoadAsync_AvailableParents_ExcludesArchivedAndSubcategories()
    {
        var food = await AddCategoryAsync("Food");
        await AddCategoryAsync("Groceries", parentId: food.Id);
        await AddCategoryAsync("Old", isArchived: true);
        await AddCategoryAsync("Transport");
        var vm = CreateVm();

        await vm.LoadAsync();

        Assert.Equal(["Food", "Transport"], vm.AvailableParents.Select(p => p.Name));
    }

    [Fact]
    public async Task LoadAsync_EditParents_ExcludesTheCategoryItself()
    {
        await AddCategoryAsync("Food");
        await AddCategoryAsync("Transport");
        var vm = CreateVm();

        await vm.LoadAsync();

        Assert.Equal(["Transport"], Row(vm, "Food").EditParents.Select(p => p.Name));
    }

    [Fact]
    public async Task LoadAsync_CanChangeParent_IsFalse_ForCategoriesWithChildren()
    {
        var food      = await AddCategoryAsync("Food");
        var archived  = await AddCategoryAsync("Gifts");
        await AddCategoryAsync("Groceries", parentId: food.Id);
        await AddCategoryAsync("Old gifts", parentId: archived.Id, isArchived: true);
        await AddCategoryAsync("Transport");
        var vm = CreateVm();

        await vm.LoadAsync();

        Assert.False(Row(vm, "Food").CanChangeParent);
        Assert.False(Row(vm, "Gifts").CanChangeParent);
        Assert.True(Row(vm, "Transport").CanChangeParent);
        Assert.True(Row(vm, "Groceries").CanChangeParent);
    }

    [Fact]
    public async Task LoadAsync_ArchivesOnDelete_IsTrue_WhenCategoryHasTransactions()
    {
        var food = await AddCategoryAsync("Food");
        await AddCategoryAsync("Transport");
        await AddTransactionAsync(food.Id);
        var vm = CreateVm();

        await vm.LoadAsync();

        Assert.True(Row(vm, "Food").ArchivesOnDelete);
        Assert.False(Row(vm, "Transport").ArchivesOnDelete);
    }

    [Fact]
    public async Task LoadAsync_ArchivesOnDelete_IsTrue_WhenCategoryHasArchivedChildren()
    {
        var food = await AddCategoryAsync("Food");
        await AddCategoryAsync("Old", parentId: food.Id, isArchived: true);
        var vm = CreateVm();

        await vm.LoadAsync();

        Assert.True(Row(vm, "Food").ArchivesOnDelete);
    }

    [Fact]
    public async Task StartEdit_SetsPendingParent_ToCurrentParent()
    {
        var food = await AddCategoryAsync("Food");
        await AddCategoryAsync("Groceries", parentId: food.Id);
        var vm = CreateVm();
        await vm.LoadAsync();
        var row = Row(vm, "Groceries");

        row.StartEditCommand!.Execute(null);

        Assert.True(row.IsEditing);
        Assert.Equal("Groceries", row.PendingName);
        Assert.Equal(food.Id, row.PendingParent?.Id);
    }

    [Fact]
    public async Task ConfirmEdit_ChangesParent_AndPersistsIt()
    {
        var food      = await AddCategoryAsync("Food");
        var transport = await AddCategoryAsync("Transport");
        var snacks    = await AddCategoryAsync("Snacks", parentId: food.Id);
        var vm = CreateVm();
        await vm.LoadAsync();
        var row = Row(vm, "Snacks");
        row.StartEditCommand!.Execute(null);
        row.PendingParent = row.EditParents.Single(p => p.Id == transport.Id);

        await Run(row.ConfirmEditCommand);

        Assert.Null(vm.Error);
        Assert.Equal(transport.Id, (await ReloadAsync(snacks.Id)).ParentId);
    }

    [Fact]
    public async Task ConfirmEdit_PromotesSubcategoryToRoot_WhenPendingParentCleared()
    {
        var food    = await AddCategoryAsync("Food");
        var snacks  = await AddCategoryAsync("Snacks", parentId: food.Id);
        var vm = CreateVm();
        await vm.LoadAsync();
        var row = Row(vm, "Snacks");
        row.StartEditCommand!.Execute(null);

        row.ClearPendingParentCommand.Execute(null);
        await Run(row.ConfirmEditCommand);

        Assert.Null(vm.Error);
        Assert.Null((await ReloadAsync(snacks.Id)).ParentId);
    }

    [Fact]
    public async Task ConfirmEdit_Fails_WhenNameAlreadyExistsOnTargetLevel()
    {
        var food      = await AddCategoryAsync("Food");
        var transport = await AddCategoryAsync("Transport");
        await AddCategoryAsync("Snacks", parentId: food.Id);
        var other = await AddCategoryAsync("Snacks", parentId: transport.Id);
        var vm = CreateVm();
        await vm.LoadAsync();
        var row = vm.Categories.Single(c => c.Id == other.Id);
        row.StartEditCommand!.Execute(null);
        row.PendingParent = row.EditParents.Single(p => p.Id == food.Id);

        await Run(row.ConfirmEditCommand);

        Assert.Equal("A category with this name already exists at this level.", vm.Error);
        Assert.Equal(transport.Id, (await ReloadAsync(other.Id)).ParentId);
    }

    [Fact]
    public async Task ConfirmEdit_Fails_WhenNameEqualsNewParentName()
    {
        var food   = await AddCategoryAsync("Food");
        var snacks = await AddCategoryAsync("Snacks");
        var vm = CreateVm();
        await vm.LoadAsync();
        var row = Row(vm, "Snacks");
        row.StartEditCommand!.Execute(null);
        row.PendingParent = row.EditParents.Single(p => p.Id == food.Id);
        row.PendingName   = "Food";

        await Run(row.ConfirmEditCommand);

        Assert.Equal("A subcategory cannot have the same name as its parent.", vm.Error);
        var entity = await ReloadAsync(snacks.Id);
        Assert.Equal("Snacks", entity.Name);
        Assert.Null(entity.ParentId);
    }

    [Fact]
    public async Task Delete_ArchivesCategory_WhenItHasTransactions()
    {
        var food = await AddCategoryAsync("Food");
        await AddTransactionAsync(food.Id);
        var vm = CreateVm();
        await vm.LoadAsync();

        await Run(Row(vm, "Food").DeleteCommand);

        Assert.Null(vm.Error);
        Assert.True(Row(vm, "Food").IsArchived);
        Assert.True((await ReloadAsync(food.Id)).IsArchived);
    }

    [Fact]
    public async Task Delete_RemovesCategory_WhenItIsUnused()
    {
        await AddCategoryAsync("Food");
        var vm = CreateVm();
        await vm.LoadAsync();

        await Run(Row(vm, "Food").DeleteCommand);

        Assert.Null(vm.Error);
        Assert.Empty(vm.Categories);
    }

    [Fact]
    public async Task Delete_SetsError_WhenCategoryHasActiveSubcategories()
    {
        var food = await AddCategoryAsync("Food");
        await AddCategoryAsync("Groceries", parentId: food.Id);
        var vm = CreateVm();
        await vm.LoadAsync();

        await Run(Row(vm, "Food").DeleteCommand);

        Assert.Equal("This category has active subcategories. Archive or delete them first.", vm.Error);
        Assert.Equal(2, vm.Categories.Count);
    }

    [Fact]
    public async Task Unarchive_ClearsArchivedFlag()
    {
        var old = await AddCategoryAsync("Old", isArchived: true);
        var vm = CreateVm();
        await vm.LoadAsync();

        await Run(Row(vm, "Old").UnarchiveCommand);

        Assert.Null(vm.Error);
        Assert.False(Row(vm, "Old").IsArchived);
        Assert.False((await ReloadAsync(old.Id)).IsArchived);
    }

    [Fact]
    public async Task Unarchive_SetsError_WhenParentIsArchived()
    {
        var parent = await AddCategoryAsync("Food", isArchived: true);
        var child  = await AddCategoryAsync("Groceries", parentId: parent.Id, isArchived: true);
        var vm = CreateVm();
        await vm.LoadAsync();

        await Run(Row(vm, "Groceries").UnarchiveCommand);

        Assert.Equal("Unarchive the parent category first.", vm.Error);
        Assert.True((await ReloadAsync(child.Id)).IsArchived);
    }
}
