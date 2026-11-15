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

    private static readonly TimeZoneInfo Zurich = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    [Theory]
    [InlineData(2026, 1, 15, 1)]
    [InlineData(2026, 7, 15, 2)]
    public void ComposeTransactionDate_UsesOffsetValidOnThatDate(int year, int month, int day, int expectedOffsetHours)
    {
        var result = AddEditTransactionViewModel.ComposeTransactionDate(new DateTime(year, month, day), 10, 30, Zurich);

        Assert.Equal(TimeSpan.FromHours(expectedOffsetHours), result.Offset);
        Assert.Equal(new DateTime(year, month, day, 10, 30, 0), result.DateTime);
    }

    [Fact]
    public void ComposeTransactionDate_IgnoresTimeOfDayOfSelectedDate()
    {
        var result = AddEditTransactionViewModel.ComposeTransactionDate(new DateTime(2026, 7, 15, 23, 59, 59), 8, 5, Zurich);

        Assert.Equal(new DateTime(2026, 7, 15, 8, 5, 0), result.DateTime);
    }

    [Fact]
    public void NewVm_DefaultsTime_ToCurrentLocalTime()
    {
        var before = DateTimeOffset.Now;
        var vm     = CreateNewVm();
        var after  = DateTimeOffset.Now;

        bool Matches(DateTimeOffset t) => vm.TimeHour == t.Hour && vm.TimeMinute == t.Minute;
        Assert.True(Matches(before) || Matches(after));
    }

    [Fact]
    public void EditVm_DefaultsTime_ToStoredLocalTime()
    {
        var tx    = BuildTransaction();
        var vm    = CreateEditVm(tx);
        var local = tx.TransactionDate.ToLocalTime();

        Assert.Equal(local.Hour, vm.TimeHour);
        Assert.Equal(local.Minute, vm.TimeMinute);
    }

    [Fact]
    public void IncrementHour_WrapsFrom23To0()
    {
        var vm = CreateNewVm();
        vm.TimeHour = 23;

        vm.IncrementHourCommand.Execute(null);

        Assert.Equal(0, vm.TimeHour);
    }

    [Fact]
    public void DecrementHour_WrapsFrom0To23()
    {
        var vm = CreateNewVm();
        vm.TimeHour = 0;

        vm.DecrementHourCommand.Execute(null);

        Assert.Equal(23, vm.TimeHour);
    }

    [Fact]
    public void IncrementMinute_WrapsFrom59To0()
    {
        var vm = CreateNewVm();
        vm.TimeMinute = 59;

        vm.IncrementMinuteCommand.Execute(null);

        Assert.Equal(0, vm.TimeMinute);
    }

    [Fact]
    public void DecrementMinute_WrapsFrom0To59()
    {
        var vm = CreateNewVm();
        vm.TimeMinute = 0;

        vm.DecrementMinuteCommand.Execute(null);

        Assert.Equal(59, vm.TimeMinute);
    }

    [Theory]
    [InlineData(2026, 1, 15)]
    [InlineData(2026, 7, 15)]
    public async Task Save_StoresDateTime_WithOffsetValidOnSelectedDate(int year, int month, int day)
    {
        var transactions = new FakeTransactionAgent();
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, transactions, new FakeCurrencyAgent([Eur]));
        await vm.LoadAsync();
        vm.AmountText   = "10.00";
        vm.SelectedDate = new DateTime(year, month, day);
        vm.TimeHour     = 10;
        vm.TimeMinute   = 30;

        await vm.SaveCommand.ExecuteAsync(null);

        var saved         = Assert.Single(transactions.Added);
        var expectedLocal = new DateTime(year, month, day, 10, 30, 0);
        Assert.Equal(TimeZoneInfo.Local.GetUtcOffset(expectedLocal), saved.TransactionDate.Offset);
        Assert.Equal(expectedLocal, saved.TransactionDate.DateTime);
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

    private sealed class FakeTransactionAgent : ITransactionAgent
    {
        public List<Transaction> Added { get; } = [];

        public Task<Result> AddAsync(Transaction transaction)
        {
            Added.Add(transaction);
            return Task.FromResult(Result.Success());
        }

        public Task<Result<IReadOnlyList<Transaction>>> FetchByAccountAsync(Guid accountId) => throw new NotImplementedException();
        public Task<Result<IReadOnlyList<Transaction>>> FetchPagedByAccountAsync(Guid accountId, int skip, int take) => throw new NotImplementedException();
        public Task<Result<Transaction?>> FetchByIdAsync(Guid id) => throw new NotImplementedException();
        public Task<Result<IReadOnlyDictionary<Guid, decimal>>> FetchTransactionSumsByAccountAsync() => throw new NotImplementedException();
        public Task<Result> UpdateAsync(Transaction transaction) => throw new NotImplementedException();
        public Task<Result> DeleteAsync(Transaction transaction) => throw new NotImplementedException();
        public Task<Result> AddTransferAsync(Transaction debit, Transaction credit) => throw new NotImplementedException();
        public Task<Result<int>> CountByCategoryAsync(Guid categoryId) => throw new NotImplementedException();
        public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCategoryAsync() => throw new NotImplementedException();
    }
}
