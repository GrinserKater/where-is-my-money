using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>What is on the screen after an account is deleted: another account is opened, or nothing when none is left (#62).</summary>
public class DeleteAccountSelectionTests
{
    private static IEnumerable<AccountRowViewModel> AllRows(MainViewModel vm) =>
        vm.Groups.SelectMany(g => g.Accounts).Concat(vm.HiddenAccounts).Concat(vm.ArchivedAccounts);

    private static AccountRowViewModel Row(MainViewModel vm, Guid id) => AllRows(vm).Single(r => r.Id == id);

    private static Guid AddAccount(TestDatabase db, string name, int sort, Guid? group = null, bool hidden = false, bool archived = false)
    {
        var id = Guid.CreateVersion7();
        db.Context.Add(new AccountEntity
        {
            Id = id, Name = name, CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = sort,
            GroupId = group, IsHidden = hidden, IsArchived = archived,
        });
        return id;
    }

    private static Guid AddGroup(TestDatabase db, string name, int sort)
    {
        var id = Guid.CreateVersion7();
        db.Context.Add(new AccountGroupEntity { Id = id, Name = name, SortOrder = sort });
        return id;
    }

    /// <summary>Puts one of the two accounts of the test database into a group, as hidden or as archived.</summary>
    private static void Place(TestDatabase db, Guid account, Guid? group = null, bool hidden = false, bool archived = false)
    {
        db.Context.SaveChanges();
        var entity = db.Context.Accounts.Single(a => a.Id == account);
        entity.GroupId = group; entity.IsHidden = hidden; entity.IsArchived = archived;
    }

    private static async Task<MainViewModel> OpenAsync(TestDatabase db, IAccountAgent? accounts = null)
    {
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
        var vm = db.CreateMainViewModel(accounts: accounts);
        await vm.LoadAsync();
        return vm;
    }

    private static async Task ShowAsync(MainViewModel vm, Guid id) => await vm.SelectAccountCommand.ExecuteAsync(Row(vm, id));

    private static async Task DeleteAsync(MainViewModel vm, Guid id)
    {
        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, id));
        await Assert.IsType<ConfirmDeleteAccountViewModel>(vm.ActiveOverlay).ConfirmCommand.ExecuteAsync(null);
    }

    private static string Open(MainViewModel vm) => Assert.IsType<TransactionListViewModel>(vm.CurrentPage).AccountName;

    // ── Within a list ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheAccountAboveIsOpened_WhenTheOpenOneIsDeleted()
    {
        using var db = new TestDatabase();
        var third = AddAccount(db, "Third", 2);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.SecondAccountId);

        await DeleteAsync(vm, db.SecondAccountId);

        Assert.Equal("Main", Open(vm));
        Assert.Equal(db.AccountId, vm.SelectedAccount!.Id);
        Assert.NotNull(Row(vm, third));
    }

    [Fact]
    public async Task TheAccountBelowIsOpened_WhenNoneIsAbove()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);

        await DeleteAsync(vm, db.AccountId);

        Assert.Equal("Savings", Open(vm));
        Assert.Equal(db.SecondAccountId, vm.SelectedAccount!.Id);
    }

    [Fact]
    public async Task TheOpenedAccount_IsLoaded_NotTheOldPageKept()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        var old = vm.CurrentPage;

        await DeleteAsync(vm, db.AccountId);

        Assert.NotSame(old, vm.CurrentPage);
    }

    // ── Another group ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WhenTheGroupHasNoOtherAccount_TheNearestAccountOfAnotherGroupIsOpened()
    {
        using var db = new TestDatabase();
        var alpha = AddGroup(db, "Alpha", 1);
        var beta  = AddGroup(db, "Beta", 2);
        Place(db, db.AccountId, alpha);
        Place(db, db.SecondAccountId, beta);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.SecondAccountId);

        await DeleteAsync(vm, db.SecondAccountId);
        Assert.Equal("Main", Open(vm));   // above

        await DeleteAsync(vm, db.AccountId);
        Assert.Null(vm.CurrentPage);      // nothing is left
    }

    [Fact]
    public async Task WhenNoGroupAboveHasAnAccount_TheNearestAccountOfAGroupBelowIsOpened()
    {
        using var db = new TestDatabase();
        var alpha = AddGroup(db, "Alpha", 1);
        var beta  = AddGroup(db, "Beta", 2);
        Place(db, db.AccountId, alpha);
        Place(db, db.SecondAccountId, beta);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);

        await DeleteAsync(vm, db.AccountId);

        Assert.Equal("Savings", Open(vm));
    }

    [Fact]
    public async Task TheGroupOfTheOpenedAccount_IsExpanded_WhenItWasCollapsed()
    {
        using var db = new TestDatabase();
        var alpha = AddGroup(db, "Alpha", 1);
        var beta  = AddGroup(db, "Beta", 2);
        Place(db, db.AccountId, alpha);
        Place(db, db.SecondAccountId, beta);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.SecondAccountId);
        vm.Groups.Single(g => g.Name == "Alpha").IsExpanded = false;
        vm.Groups.Single(g => g.Name == "Beta").IsExpanded  = false;

        await DeleteAsync(vm, db.SecondAccountId);

        Assert.Equal("Main", Open(vm));
        Assert.True(vm.Groups.Single(g => g.Name == "Alpha").IsExpanded);
        Assert.False(vm.Groups.Single(g => g.Name == "Beta").IsExpanded);   // only the group of the opened account
    }

    // ── Another kind of accounts ────────────────────────────────────────────────────────

    [Fact]
    public async Task AfterTheLastNotHiddenAccount_AHiddenOneIsOpened_AndItsSectionIsExpanded()
    {
        using var db = new TestDatabase();
        Place(db, db.SecondAccountId, hidden: true);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        vm.IsHiddenSectionExpanded   = false;
        vm.IsArchivedSectionExpanded = false;

        await DeleteAsync(vm, db.AccountId);

        Assert.Equal("Savings", Open(vm));
        Assert.True(vm.IsHiddenSectionExpanded);
        Assert.False(vm.IsArchivedSectionExpanded);
    }

    [Fact]
    public async Task AfterTheLastNotHiddenAccount_WithNoHiddenOne_AnArchivedOneIsOpened_AndItsSectionIsExpanded()
    {
        using var db = new TestDatabase();
        Place(db, db.SecondAccountId, archived: true);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        vm.IsArchivedSectionExpanded = false;
        vm.IsHiddenSectionExpanded   = false;

        await DeleteAsync(vm, db.AccountId);

        Assert.Equal("Savings", Open(vm));
        Assert.True(vm.IsArchivedSectionExpanded);
        Assert.False(vm.IsHiddenSectionExpanded);
    }

    [Fact]
    public async Task AfterTheLastHiddenAccount_ANotHiddenOneIsOpened()
    {
        using var db = new TestDatabase();
        Place(db, db.SecondAccountId, hidden: true);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.SecondAccountId);

        await DeleteAsync(vm, db.SecondAccountId);

        Assert.Equal("Main", Open(vm));
    }

    [Fact]
    public async Task AfterTheLastArchivedAccount_ANotHiddenOneIsOpened_BeforeAHiddenOne()
    {
        using var db = new TestDatabase();
        Place(db, db.SecondAccountId, archived: true);
        AddAccount(db, "Hidden", 2, hidden: true);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.SecondAccountId);

        await DeleteAsync(vm, db.SecondAccountId);

        Assert.Equal("Main", Open(vm));
    }

    [Fact]
    public async Task AfterAnArchivedAccountThatIsAlsoHidden_TheOtherHiddenAccountIsOpened()
    {
        using var db = new TestDatabase();
        Place(db, db.AccountId, hidden: true);
        Place(db, db.SecondAccountId, hidden: true, archived: true);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.SecondAccountId);

        await DeleteAsync(vm, db.SecondAccountId);

        Assert.Equal("Main", Open(vm));
    }

    // ── Nothing left ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WhenNoAccountIsLeft_TheMainAreaIsEmpty()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        await DeleteAsync(vm, db.SecondAccountId);
        Assert.Equal("Main", Open(vm));

        await DeleteAsync(vm, db.AccountId);

        Assert.Null(vm.CurrentPage);
        Assert.Null(vm.SelectedAccount);
        Assert.Empty(AllRows(vm));
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task AnAccountOpenedAfterTheEmptyScreen_ShowsItsOwnList()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        await DeleteAsync(vm, db.SecondAccountId);
        await DeleteAsync(vm, db.AccountId);
        var added = AddAccount(db, "Fresh", 0);
        db.Context.SaveChanges();
        await vm.LoadAsync();

        await ShowAsync(vm, added);

        Assert.Equal("Fresh", Open(vm));
    }

    // ── Search and filters ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheSearch_StaysWhenTheOtherAccountIsOpened()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        page.SearchText    = "rent";
        page.FilterExpense = true;

        await DeleteAsync(vm, db.AccountId);

        var next = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal("Savings", next.AccountName);
        Assert.Equal("rent", next.SearchText);
        Assert.True(next.FilterExpense);
    }

    // ── What does not change ────────────────────────────────────────────────────────────

    [Fact]
    public async Task DeletingAnAccountThatIsNotOpen_KeepsTheOpenOne()
    {
        using var db = new TestDatabase();
        var third = AddAccount(db, "Third", 2);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);

        await DeleteAsync(vm, third);

        Assert.Equal("Main", Open(vm));
        Assert.Equal(db.AccountId, vm.SelectedAccount!.Id);
    }

    [Fact]
    public async Task DeletingAnAccountWhenNoneIsOpen_OpensNothing()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);

        await DeleteAsync(vm, db.AccountId);

        Assert.Null(vm.CurrentPage);
        Assert.Null(vm.SelectedAccount);
    }

    [Fact]
    public async Task DeletingTheOtherAccountOfATransfer_KeepsTheOpenOne_WhoseBalanceChanges()
    {
        using var db = new TestDatabase();
        var date  = new DateTimeOffset(2026, 3, 14, 10, 0, 0, TimeSpan.Zero);
        var outId = Guid.CreateVersion7();
        var inId  = Guid.CreateVersion7();
        TransactionEntity Leg(Guid account, bool debit, Guid id, Guid linked) => new()
        {
            Id = id, AccountId = account, Type = "Transfer", Amount = 30m, ConvertedAmount = 30m, CurrencyCode = "EUR",
            AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = debit, TransactionDate = date,
            TransactionDateTicks = date.UtcTicks, CreatedAt = date, UpdatedAt = date, LinkedTransactionId = linked,
        };
        db.Context.AddRange(Leg(db.SecondAccountId, true, outId, inId), Leg(db.AccountId, false, inId, outId));
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Single(page.Transactions);
        Assert.Equal(30m, Row(vm, db.AccountId).Balance);

        await DeleteAsync(vm, db.SecondAccountId);

        Assert.Equal("Main", Open(vm));
        Assert.Empty(Assert.IsType<TransactionListViewModel>(vm.CurrentPage).Transactions);
        Assert.Equal(0m, Row(vm, db.AccountId).Balance);
    }

    [Fact]
    public async Task WhenTheDeletionFails_TheOpenAccountStaysAsItIs()
    {
        using var db = new TestDatabase();
        var agent = new SteerableAccountAgent(new AccountAgent(new AccountRepository(db.Context)))
        {
            OnDelete = () => Task.FromResult(Result.Failure(new InvalidOperationException("boom"))),
        };
        var vm = await OpenAsync(db, agent);
        await ShowAsync(vm, db.AccountId);
        var page = vm.CurrentPage;

        await DeleteAsync(vm, db.AccountId);

        Assert.Same(page, vm.CurrentPage);
        Assert.Equal(db.AccountId, vm.SelectedAccount!.Id);
        Assert.Equal("Failed to delete account. Please try again.", vm.Error);
    }
}
