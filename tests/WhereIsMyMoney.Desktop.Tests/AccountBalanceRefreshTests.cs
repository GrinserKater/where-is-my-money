using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>After a change in one account (e.g. a transfer) every balance in the sidebar and the net wealth are up to date.</summary>
public class AccountBalanceRefreshTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static MainViewModel CreateMain(TestDatabase db) => new(
        new AccountAgent(new AccountRepository(db.Context)),
        new AccountGroupAgent(new AccountGroupRepository(db.Context)),
        new CurrencyAgent(new CurrencyRepository(db.Context)),
        db.Transactions, db.Categories, db.Counterparties, db.Tags);

    private static AccountRowViewModel Row(Guid id, string name, decimal initial, bool archived = false) => new()
    {
        Id = id, Name = name, CurrencyCode = "EUR", InitialBalance = initial, Balance = initial, IsArchived = archived,
    };

    private static Transaction Leg(Guid accountId, bool isDebit, decimal amount) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = accountId, Type = TransactionType.Transfer,
        Amount = amount, ConvertedAmount = amount, Currency = Eur, AccountCurrencyCode = "EUR",
        ExchangeRate = 1m, IsDebit = isDebit,
        TransactionDate = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    private static (MainViewModel Vm, AccountRowViewModel Main, AccountRowViewModel Savings) CreateWithRows(TestDatabase db)
    {
        var vm      = CreateMain(db);
        var main    = Row(db.AccountId, "Main", 1000m);
        var savings = Row(db.SecondAccountId, "Savings", 500m);
        var group   = new AccountGroupViewModel { Id = Guid.Empty, Name = "Ungrouped" };
        group.Accounts.Add(main);
        group.Accounts.Add(savings);
        vm.Groups.Add(group);
        return (vm, main, savings);
    }

    [Fact]
    public Task Refresh_UpdatesTheBalanceOfBothAccountsOfATransfer_AndTheNetWealth() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, main, savings) = CreateWithRows(db);
        await db.Transactions.AddTransferAsync(Leg(db.AccountId, true, 100m), Leg(db.SecondAccountId, false, 100m));

        await vm.RefreshAccountBalancesAsync();

        Assert.Equal(900m, main.Balance);
        Assert.Equal(600m, savings.Balance);
        Assert.Equal(1500m, vm.NetWealth);
    });

    [Fact]
    public Task Refresh_CoversHiddenAndArchivedAccounts_ButArchivedOnesAreNotInTheNetWealth() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, main, savings) = CreateWithRows(db);
        vm.Groups.Single().Accounts.Remove(savings);
        var archived = Row(db.SecondAccountId, "Savings", 500m, archived: true);
        vm.ArchivedAccounts.Add(archived);
        await db.Transactions.AddTransferAsync(Leg(db.AccountId, true, 100m), Leg(db.SecondAccountId, false, 100m));

        await vm.RefreshAccountBalancesAsync();

        Assert.Equal(900m, main.Balance);
        Assert.Equal(600m, archived.Balance);
        Assert.Equal(900m, vm.NetWealth);
    });

    [Fact]
    public Task Refresh_WithoutTransactions_ResetsToTheInitialBalances() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, main, savings) = CreateWithRows(db);
        main.Balance = 1m; savings.Balance = 2m;

        await vm.RefreshAccountBalancesAsync();

        Assert.Equal(1000m, main.Balance);
        Assert.Equal(500m, savings.Balance);
        Assert.Equal(1500m, vm.NetWealth);
    });

    [Fact]
    public Task SelectingAnAccount_ShowsTheNamesOfTheOtherAccountsOfItsTransfers() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, main, _) = CreateWithRows(db);
        await db.Transactions.AddTransferAsync(Leg(db.AccountId, true, 100m), Leg(db.SecondAccountId, false, 100m));

        await vm.SelectAccountCommand.ExecuteAsync(main);

        var list = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        Assert.Equal("→ Savings", list.Transactions.Single().TransferText);
    });

    [Fact]
    public Task DeletingATransfer_UpdatesTheBalanceOfTheOtherAccountInTheSidebar() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, main, savings) = CreateWithRows(db);
        await db.Transactions.AddTransferAsync(Leg(db.AccountId, true, 100m), Leg(db.SecondAccountId, false, 100m));
        await vm.RefreshAccountBalancesAsync();
        Assert.Equal(600m, savings.Balance);
        await vm.SelectAccountCommand.ExecuteAsync(main);
        var list = (TransactionListViewModel)vm.CurrentPage!;

        list.RequestDeleteTransactionCommand.Execute(list.Transactions.Single());
        ((ConfirmDeleteTransactionViewModel)vm.ActiveOverlay!).ConfirmCommand.Execute(null);
        for (var i = 0; i < 100 && savings.Balance != 500m; i++)
            await Task.Delay(20);

        Assert.Equal(1000m, main.Balance);
        Assert.Equal(500m, savings.Balance);
        Assert.Equal(1500m, vm.NetWealth);
    });

    [Fact]
    public Task UndoingTheDeletion_UpdatesBothBalancesAgain() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, main, savings) = CreateWithRows(db);
        await db.Transactions.AddTransferAsync(Leg(db.AccountId, true, 100m), Leg(db.SecondAccountId, false, 100m));
        await vm.SelectAccountCommand.ExecuteAsync(main);
        var list = (TransactionListViewModel)vm.CurrentPage!;
        list.RequestDeleteTransactionCommand.Execute(list.Transactions.Single());
        ((ConfirmDeleteTransactionViewModel)vm.ActiveOverlay!).ConfirmCommand.Execute(null);
        for (var i = 0; i < 100 && list.Transactions.Count > 0; i++)
            await Task.Delay(20);

        await list.UndoDeleteCommand.ExecuteAsync(null);

        Assert.Equal(900m, main.Balance);
        Assert.Equal(600m, savings.Balance);
    });

    [Fact]
    public Task TheTransactionDialog_OffersTheAccountsOfTheSidebar_WithoutTheArchivedOnes() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, main, savings) = CreateWithRows(db);
        var archived = Row(Guid.CreateVersion7(), "Old", 0m, archived: true);
        vm.ArchivedAccounts.Add(archived);
        await vm.SelectAccountCommand.ExecuteAsync(main);
        var list = (TransactionListViewModel)vm.CurrentPage!;

        await list.OpenAddTransactionCommand.ExecuteAsync(null);

        var dialog = Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);
        Assert.Equal(["Main", "Savings"], dialog.AvailableAccounts.Select(a => a.Name));
        Assert.Equal(main.Id, dialog.SourceAccount!.Id);
        _ = savings;
    });
}
