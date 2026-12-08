using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>Which row of the sidebar is marked as the open account (#62): the row of the account whose transactions are shown.</summary>
public class AccountRowSelectionTests
{
    private static IEnumerable<AccountRowViewModel> AllRows(MainViewModel vm) =>
        vm.Groups.SelectMany(g => g.Accounts).Concat(vm.HiddenAccounts).Concat(vm.ArchivedAccounts);

    private static AccountRowViewModel Row(MainViewModel vm, Guid id) => AllRows(vm).Single(r => r.Id == id);

    private static List<Guid> Selected(MainViewModel vm) => AllRows(vm).Where(r => r.IsSelected).Select(r => r.Id).ToList();

    private static Guid AddAccount(TestDatabase db, string name, int sort, bool hidden = false, bool archived = false)
    {
        var id = Guid.CreateVersion7();
        db.Context.Add(new AccountEntity
        {
            Id = id, Name = name, CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = sort, IsHidden = hidden, IsArchived = archived,
        });
        return id;
    }

    private static async Task<MainViewModel> OpenAsync(TestDatabase db)
    {
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        return vm;
    }

    private static async Task ShowAsync(MainViewModel vm, Guid id) => await vm.SelectAccountCommand.ExecuteAsync(Row(vm, id));

    [Fact]
    public async Task WhenNoAccountIsOpen_NoRowIsSelected()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);

        Assert.Empty(Selected(vm));
    }

    [Fact]
    public async Task TheRowOfTheOpenAccount_IsSelected_AndOnlyThatOne()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);

        await ShowAsync(vm, db.SecondAccountId);

        Assert.Equal([db.SecondAccountId], Selected(vm));
    }

    [Fact]
    public async Task OpeningAnotherAccount_MovesTheSelection()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        var first = Row(vm, db.AccountId);

        await ShowAsync(vm, db.SecondAccountId);

        Assert.False(first.IsSelected);
        Assert.Equal([db.SecondAccountId], Selected(vm));
    }

    [Fact]
    public async Task HiddenAndArchivedRows_AreSelectedToo()
    {
        using var db = new TestDatabase();
        var hidden   = AddAccount(db, "Hidden", 2, hidden: true);
        var archived = AddAccount(db, "Old", 3, archived: true);
        var vm = await OpenAsync(db);

        await ShowAsync(vm, hidden);
        Assert.Equal([hidden], Selected(vm));

        await ShowAsync(vm, archived);
        Assert.Equal([archived], Selected(vm));
    }

    [Fact]
    public async Task TheSelection_SurvivesTheReloadOfTheSidebar()
    {
        using var db = new TestDatabase();
        var third = AddAccount(db, "Third", 2);
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);

        await vm.HideAccountCommand.ExecuteAsync(Row(vm, third));

        Assert.Equal([db.AccountId], Selected(vm));
    }

    [Fact]
    public async Task WhenTheOpenAccountIsHidden_ItsNewRowIsSelected()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);

        await vm.HideAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        Assert.Equal([db.AccountId], Selected(vm));
        Assert.Contains(vm.HiddenAccounts, r => r.Id == db.AccountId && r.IsSelected);
    }

    [Fact]
    public async Task WhenTheOpenAccountIsDeleted_TheOpenedOneIsSelected_ThenNoneWhenNoneIsLeft()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await ShowAsync(vm, db.AccountId);
        var deleted = Row(vm, db.AccountId);

        await vm.DeleteAccountCommand.ExecuteAsync(deleted);
        await Assert.IsType<ConfirmDeleteAccountViewModel>(vm.ActiveOverlay).ConfirmCommand.ExecuteAsync(null);

        Assert.False(deleted.IsSelected);
        Assert.Equal([db.SecondAccountId], Selected(vm));

        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.SecondAccountId));
        await Assert.IsType<ConfirmDeleteAccountViewModel>(vm.ActiveOverlay).ConfirmCommand.ExecuteAsync(null);

        Assert.Empty(Selected(vm));
    }

    [Fact]
    public async Task TheSelection_IsPublishedToTheView()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        var row = Row(vm, db.AccountId);
        var changes = new List<string?>();
        row.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        await ShowAsync(vm, db.AccountId);

        Assert.Contains(nameof(AccountRowViewModel.IsSelected), changes);
    }
}
