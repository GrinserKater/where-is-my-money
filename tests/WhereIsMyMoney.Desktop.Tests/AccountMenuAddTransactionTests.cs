using System.Reflection;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The "Add transaction…" item of the account context menu.</summary>
public class AccountMenuAddTransactionTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static MainViewModel CreateMain(TestDatabase db) => new(
        new AccountAgent(new AccountRepository(db.Context)),
        new AccountGroupAgent(new AccountGroupRepository(db.Context)),
        new CurrencyAgent(new CurrencyRepository(db.Context)),
        db.Transactions, db.Categories, db.Counterparties, db.Tags);

    /// <summary>Builds a row the way the sidebar does (with its commands), without loading the accounts from the database.</summary>
    private static AccountRowViewModel ToRow(MainViewModel vm, Account account) =>
        (AccountRowViewModel)typeof(MainViewModel)
            .GetMethod("ToRow", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, [account, new Dictionary<Guid, decimal>()])!;

    private static Account AccountOf(Guid id, string name, bool archived = false, bool hidden = false) => new()
    {
        Id = id, Name = name, Currency = Eur, IsArchived = archived, IsHidden = hidden,
    };

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
        Assert.True(condition(), "Condition was not met in time.");
    }

    [Fact]
    public Task ActiveAndHiddenAccounts_HaveTheCommand_ArchivedOnesDoNot() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = CreateMain(db);

        var active   = ToRow(vm, AccountOf(db.AccountId, "Main"));
        var hidden   = ToRow(vm, AccountOf(db.SecondAccountId, "Savings", hidden: true));
        var archived = ToRow(vm, AccountOf(Guid.CreateVersion7(), "Old", archived: true));

        Assert.NotNull(active.AddTransactionCommand);
        Assert.NotNull(hidden.AddTransactionCommand);
        Assert.Null(archived.AddTransactionCommand);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCommand_OpensThatAccountAndItsNewTransactionDialog() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm      = CreateMain(db);
        var main    = ToRow(vm, AccountOf(db.AccountId, "Main"));
        var savings = ToRow(vm, AccountOf(db.SecondAccountId, "Savings"));
        var group   = new AccountGroupViewModel { Id = Guid.Empty, Name = "Ungrouped" };
        group.Accounts.Add(main);
        group.Accounts.Add(savings);
        vm.Groups.Add(group);
        await vm.SelectAccountCommand.ExecuteAsync(main);   // another account is open

        savings.AddTransactionCommand!.Execute(null);
        await WaitUntilAsync(() => vm.ActiveOverlay is AddEditTransactionViewModel);

        Assert.Same(savings, vm.SelectedAccount);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal("Savings", page.AccountName);
        var dialog = Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);
        Assert.False(dialog.IsEditMode);
        Assert.Equal("New Transaction", dialog.Title);
        Assert.Equal(savings.Id, dialog.SourceAccount!.Id);
    });

    [Fact]
    public Task TheCommand_IsDisabledWhileAnOverlayIsOpen() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm  = CreateMain(db);
        var row = ToRow(vm, AccountOf(db.AccountId, "Main"));
        Assert.True(vm.AddTransactionToAccountCommand.CanExecute(row));

        vm.ActiveOverlay = new TagManagementViewModel(db.Tags, () => { });

        Assert.False(vm.AddTransactionToAccountCommand.CanExecute(row));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheAccountContextMenu_HasAnAddTransactionItem_ShownOnlyWhenTheRowHasTheCommand() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var vm      = CreateMain(db);
        var active  = ToRow(vm, AccountOf(db.AccountId, "Main"));
        // A row without the command, like an archived account's.
        var without = new AccountRowViewModel { Id = Guid.CreateVersion7(), Name = "Plain", CurrencyCode = "EUR", InitialBalance = 0m };
        var group = new AccountGroupViewModel { Id = Guid.Empty, Name = "Ungrouped" };
        group.Accounts.Add(active);
        group.Accounts.Add(without);
        vm.Groups.Add(group);
        var view   = new AccountsView { DataContext = vm };
        var window = new Window { Content = view, Width = 400, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Button ButtonOf(AccountRowViewModel row) => view.GetVisualDescendants().OfType<Button>()
            .Single(b => b.ContextMenu is not null && ReferenceEquals(b.DataContext, row));

        // The menu items get their bindings when the menu is opened.
        var activeButton = ButtonOf(active);
        activeButton.ContextMenu!.Open(activeButton);
        Dispatcher.UIThread.RunJobs();
        var activeItem = activeButton.ContextMenu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Add transaction…");
        Assert.Same(active.AddTransactionCommand, activeItem.Command);
        Assert.True(activeItem.IsEffectivelyVisible);
        activeButton.ContextMenu.Close();

        var plainButton = ButtonOf(without);
        plainButton.ContextMenu!.Open(plainButton);
        Dispatcher.UIThread.RunJobs();
        var plainItem = plainButton.ContextMenu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Add transaction…");
        Assert.False(plainItem.IsEffectivelyVisible);
        await Task.CompletedTask;
    });
}
