using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// Editing an account in its dialog (#62): what the dialog does not show (the position of the account in the list, whether it is
/// archived, its external id) is kept, so the account does not jump to the top of its list.
/// </summary>
public class EditAccountKeepsPositionTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static IEnumerable<AccountRowViewModel> AllRows(MainViewModel vm) =>
        vm.Groups.SelectMany(g => g.Accounts).Concat(vm.HiddenAccounts).Concat(vm.ArchivedAccounts);

    private static List<string> Names(IEnumerable<AccountRowViewModel> rows) => rows.Select(r => r.Name).ToList();

    private static Guid AddAccount(TestDatabase db, string name, int sort, bool hidden = false, bool archived = false,
        Guid? group = null, string? externalId = null)
    {
        var id = Guid.CreateVersion7();
        db.Context.Add(new AccountEntity
        {
            Id = id, Name = name, CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = sort, IsHidden = hidden, IsArchived = archived,
            GroupId = group, ExternalSource = externalId is null ? null : "DebitAndCredit", ExternalId = externalId,
        });
        return id;
    }

    private static AccountEntity Stored(TestDatabase db, Guid id)
    {
        db.Context.ChangeTracker.Clear();
        return db.Context.Accounts.Single(a => a.Id == id);
    }

    private static async Task<AddEditAccountViewModel> OpenDialogAsync(TestDatabase db, Guid id, params AccountGroup[] groups) =>
        await OpenDialogAsync(db, id, withTransactions: false, groups);

    private static async Task<AddEditAccountViewModel> OpenDialogAsync(
        TestDatabase db, Guid id, bool withTransactions, params AccountGroup[] groups)
    {
        db.Context.ChangeTracker.Clear();
        var agent   = new AccountAgent(new AccountRepository(db.Context));
        var account = (await agent.FetchAccountByIdAsync(id)).Value!;
        return new AddEditAccountViewModel(
            agent, new AccountGroupAgent(new AccountGroupRepository(db.Context)), () => { }, groups, [Eur], account,
            withTransactions ? db.Transactions : null);
    }

    private static async Task<MainViewModel> LoadedAsync(TestDatabase db)
    {
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        return vm;
    }

    // ── The position ────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangingTheColour_DoesNotMoveTheAccount(bool hidden)
    {
        using var db = new TestDatabase();
        // the two accounts of the database are the first two of the list (not hidden); the hidden ones come on their own
        var first  = AddAccount(db, "First", 10, hidden);
        var second = AddAccount(db, "Second", 11, hidden);
        var third  = AddAccount(db, "Third", 12, hidden);
        var fourth = AddAccount(db, "Fourth", 13, hidden);
        var vm = await LoadedAsync(db);
        IEnumerable<AccountRowViewModel> List() => hidden ? vm.HiddenAccounts : vm.Groups.SelectMany(g => g.Accounts).Skip(2);
        Assert.Equal(["First", "Second", "Third", "Fourth"], Names(List()));

        var dialog = await OpenDialogAsync(db, third);
        dialog.Color = "#2E7D32";
        await dialog.SaveCommand.ExecuteAsync(null);
        await vm.LoadAsync();

        Assert.Equal(["First", "Second", "Third", "Fourth"], Names(List()));
        Assert.Equal(12, Stored(db, third).SortOrder);
        Assert.Equal("#2E7D32", Stored(db, third).Color);
        Assert.Equal([10, 11, 13], new[] { first, second, fourth }.Select(id => Stored(db, id).SortOrder));
    }

    [Fact]
    public async Task ChangingTheColour_OfAnAccountOfAGroup_DoesNotMoveIt()
    {
        using var db = new TestDatabase();
        var group = Guid.CreateVersion7();
        db.Context.Add(new AccountGroupEntity { Id = group, Name = "Savings", SortOrder = 1 });
        AddAccount(db, "G1", 20, group: group);
        var g2 = AddAccount(db, "G2", 21, group: group);
        AddAccount(db, "G3", 22, group: group);
        var vm = await LoadedAsync(db);

        var dialog = await OpenDialogAsync(db, g2, new AccountGroup { Id = group, Name = "Savings" });
        dialog.Color = "#1565C0";
        await dialog.SaveCommand.ExecuteAsync(null);
        await vm.LoadAsync();

        Assert.Equal(["G1", "G2", "G3"], Names(vm.Groups.Single(g => g.Name == "Savings").Accounts));
        Assert.Equal(21, Stored(db, g2).SortOrder);
    }

    [Fact]
    public async Task TheMenuItemEdit_KeepsThePosition_ThroughTheWholeFlow()
    {
        using var db = new TestDatabase();
        var third = AddAccount(db, "Third", 12);
        AddAccount(db, "Fourth", 13);
        var vm = await LoadedAsync(db);
        Assert.Equal(["Main", "Savings", "Third", "Fourth"], Names(AllRows(vm)));

        await vm.OpenEditAccountCommand.ExecuteAsync(AllRows(vm).Single(r => r.Id == third));
        var dialog = Assert.IsType<AddEditAccountViewModel>(vm.ActiveOverlay);
        dialog.Color = "#2E7D32";
        await dialog.SaveCommand.ExecuteAsync(null);
        for (var i = 0; i < 100 && AllRows(vm).Single(r => r.Id == third).Color != "#2E7D32"; i++) await Task.Delay(20);   // the sidebar reloads in the background

        Assert.Null(vm.ActiveOverlay);
        Assert.Equal(["Main", "Savings", "Third", "Fourth"], Names(AllRows(vm)));
    }

    // ── What else is kept ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheDialog_KeepsWhetherTheAccountIsArchived_AndItsExternalId()
    {
        using var db = new TestDatabase();
        var id = AddAccount(db, "Old", 7, archived: true, externalId: "ext-1");
        db.Context.SaveChanges();

        var dialog = await OpenDialogAsync(db, id);
        dialog.Color = "#2E7D32";
        await dialog.SaveCommand.ExecuteAsync(null);

        var stored = Stored(db, id);
        Assert.True(stored.IsArchived);
        Assert.Equal(7, stored.SortOrder);
        Assert.Equal("DebitAndCredit", stored.ExternalSource);
        Assert.Equal("ext-1", stored.ExternalId);
    }

    [Fact]
    public async Task WhatTheDialogShows_IsStillSaved()
    {
        using var db = new TestDatabase();
        var group = Guid.CreateVersion7();
        db.Context.Add(new AccountGroupEntity { Id = group, Name = "Savings", SortOrder = 1 });
        var id = AddAccount(db, "Plain", 5);
        db.Context.SaveChanges();

        var dialog = await OpenDialogAsync(db, id, new AccountGroup { Id = group, Name = "Savings" });
        dialog.Name        = "Renamed";
        dialog.IsHidden    = true;
        dialog.Icon        = "house";
        dialog.Color       = "#1565C0";
        dialog.SelectedGroup = dialog.AvailableGroups.Single();
        await dialog.SaveCommand.ExecuteAsync(null);

        var stored = Stored(db, id);
        Assert.Equal("Renamed", stored.Name);
        Assert.True(stored.IsHidden);
        Assert.False(stored.IsArchived);
        Assert.Equal("house", stored.Icon);
        Assert.Equal("#1565C0", stored.Color);
        Assert.Equal(group, stored.GroupId);
        Assert.Equal(5, stored.SortOrder);
    }

    [Fact]
    public async Task ANewAccount_HasItsOwnId_ItsBalance_AndIsNotArchivedAndHasNoExternalId()
    {
        using var db = new TestDatabase();
        var agent  = new AccountAgent(new AccountRepository(db.Context));
        var dialog = new AddEditAccountViewModel(
            agent, new AccountGroupAgent(new AccountGroupRepository(db.Context)), () => { }, [], [Eur]);
        dialog.Name             = "Fresh";
        dialog.SelectedCurrency = Eur;
        dialog.InitialBalanceText = "123.45";
        await dialog.SaveCommand.ExecuteAsync(null);

        db.Context.ChangeTracker.Clear();
        var stored = db.Context.Accounts.Single(a => a.Name == "Fresh");
        Assert.NotEqual(Guid.Empty, stored.Id);
        Assert.Equal(123.45m, stored.InitialBalance);
        Assert.False(stored.IsArchived);
        Assert.Null(stored.ExternalSource);
        Assert.Null(stored.ExternalId);
    }

    [Fact]
    public async Task ChangingTheBalance_OfAnExistingAccount_KeepsItsInitialBalance_AndAddsAnAdjustment()
    {
        using var db = new TestDatabase();
        var id = AddAccount(db, "Plain", 5);
        db.Context.Accounts.Local.Single(a => a.Id == id).InitialBalance = 100m;
        db.Context.SaveChanges();

        var dialog = await OpenDialogAsync(db, id, withTransactions: true);
        dialog.InitialBalanceText = "250";
        await dialog.SaveCommand.ExecuteAsync(null);

        Assert.Equal(100m, Stored(db, id).InitialBalance);
        var adjustment = Assert.Single(db.Context.Transactions.Where(t => t.AccountId == id).ToList());
        Assert.Equal("BalanceAdjustment", adjustment.Type);
        Assert.Equal(150m, adjustment.Amount);
    }
}
