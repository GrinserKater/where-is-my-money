using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests;

public class AddEditTransactionViewModelTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction BuildTransaction() => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = Guid.NewGuid(),
        Type                = TransactionType.Expense,
        Amount              = 100m,
        ConvertedAmount     = 100m,
        Currency            = Eur,
        AccountCurrencyCode = "EUR",
        ExchangeRate        = 1m,
        IsDebit             = true,
        TransactionDate     = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    private static AddEditTransactionViewModel CreateEditVm(Transaction tx) =>
        new(tx.AccountId, "EUR", () => { }, null!, new FakeCurrencyAgent([Eur]), editTransaction: tx);

    private static AddEditTransactionViewModel CreateNewVm() =>
        new(Guid.NewGuid(), "EUR", () => { }, null!, new FakeCurrencyAgent([Eur]));

    [Fact]
    public async Task Save_IsDisabled_InEditMode_WhenNothingChanged()
    {
        var vm = CreateEditVm(BuildTransaction());
        await vm.LoadAsync();

        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_IsEnabled_InEditMode_AfterChangingField()
    {
        var vm = CreateEditVm(BuildTransaction());
        await vm.LoadAsync();

        vm.SelectedType = TransactionType.Income;

        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_IsDisabled_InEditMode_AfterRevertingAllChanges()
    {
        var vm = CreateEditVm(BuildTransaction());
        await vm.LoadAsync();

        vm.SelectedType = TransactionType.Income;
        Assert.True(vm.SaveCommand.CanExecute(null));

        vm.SelectedType = TransactionType.Expense;
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_IsEnabled_ForNewTransaction_WhenFormValid()
    {
        var vm = CreateNewVm();
        await vm.LoadAsync();

        vm.AmountText = "50.00";

        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    private static Category Cat(string name, Guid? parentId = null, bool archived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        ParentId   = parentId,
        IsArchived = archived,
    };

    private static AddEditTransactionViewModel CreateNewVm(FakeCategoryAgent categories) =>
        new(Guid.NewGuid(), "EUR", () => { }, null!, new FakeCurrencyAgent([Eur]), categories);

    private static AddEditTransactionViewModel CreateEditVm(Transaction tx, FakeCategoryAgent categories) =>
        new(tx.AccountId, "EUR", () => { }, null!, new FakeCurrencyAgent([Eur]), categories, tx);

    [Fact]
    public async Task LoadAsync_ExcludesArchivedCategories()
    {
        var vm = CreateNewVm(new FakeCategoryAgent([Cat("Food"), Cat("Old", archived: true)]));

        await vm.LoadAsync();

        Assert.Equal(["Food"], vm.AvailableCategories.Select(c => c.Name));
    }

    [Fact]
    public async Task LoadAsync_KeepsArchivedCategory_OfEditedTransaction()
    {
        var old = Cat("Old", archived: true);
        var vm  = CreateEditVm(BuildTransaction() with { CategoryId = old.Id },
                               new FakeCategoryAgent([Cat("Food"), old]));

        await vm.LoadAsync();

        Assert.Contains(vm.AvailableCategories, c => c.Id == old.Id && c.IsArchived);
        Assert.Equal(old.Id, vm.SelectedCategory?.Id);
        Assert.True(vm.IsSelectedCategoryArchived);
    }

    [Fact]
    public async Task IsSelectedCategoryArchived_IsFalse_ForActiveCategory()
    {
        var food = Cat("Food");
        var vm   = CreateEditVm(BuildTransaction() with { CategoryId = food.Id },
                                new FakeCategoryAgent([food]));

        await vm.LoadAsync();

        Assert.Equal(food.Id, vm.SelectedCategory?.Id);
        Assert.False(vm.IsSelectedCategoryArchived);
    }

    [Theory]
    [InlineData("gro", true)]
    [InlineData("FOOD", true)]
    [InlineData("old", false)]
    [InlineData("zzz", false)]
    [InlineData("", true)]
    public async Task HasCategoryMatches_MatchesNameOrParentName_ForActiveCategoriesOnly(string text, bool expected)
    {
        var food = Cat("Food");
        var vm   = CreateNewVm(new FakeCategoryAgent(
            [food, Cat("Groceries", parentId: food.Id), Cat("Old", archived: true)]));
        await vm.LoadAsync();

        Assert.Equal(expected, vm.HasCategoryMatches(text));
    }

    [Fact]
    public async Task HasCategoryMatches_IsFalse_ForEmptyText_WhenNoActiveCategories()
    {
        var vm = CreateNewVm(new FakeCategoryAgent([Cat("Old", archived: true)]));
        await vm.LoadAsync();

        Assert.False(vm.HasCategoryMatches(""));
    }

    [Fact]
    public async Task Save_IsBlocked_WhenNewCategoryNameMatchesArchivedRootCategory()
    {
        var categories = new FakeCategoryAgent([Cat("Food"), Cat("Old", archived: true)]);
        var vm         = CreateNewVm(categories);
        await vm.LoadAsync();
        vm.AmountText   = "10.00";
        vm.CategoryText = "old";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("A category named \"old\" is archived. Restore it in Categories first.", vm.SaveError);
        Assert.Empty(categories.Added);
    }

    private sealed class FakeCurrencyAgent(IReadOnlyList<Currency> currencies) : ICurrencyAgent
    {
        public Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync() =>
            Task.FromResult(Result<IReadOnlyList<Currency>>.Success(currencies));
    }

    private sealed class FakeCategoryAgent(IReadOnlyList<Category> categories) : ICategoryAgent
    {
        public List<Category> Added { get; } = [];

        public Task<Result<IReadOnlyList<Category>>> FetchAllAsync() =>
            Task.FromResult(Result<IReadOnlyList<Category>>.Success(categories));

        public Task<Result> AddAsync(Category category)
        {
            Added.Add(category);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<int>> CountTransactionsAsync(Guid categoryId) => throw new NotImplementedException();
        public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() => throw new NotImplementedException();
        public Task<Result> UpdateAsync(Category category) => throw new NotImplementedException();
        public Task<Result> DeleteAsync(Category category) => throw new NotImplementedException();
        public Task<Result> ArchiveAsync(Category category) => throw new NotImplementedException();
        public Task<Result> UnarchiveAsync(Category category) => throw new NotImplementedException();
    }
}
