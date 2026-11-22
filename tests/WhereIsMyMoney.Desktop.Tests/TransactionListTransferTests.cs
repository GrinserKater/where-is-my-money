using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>How the two legs of a transfer appear in the lists, and how they are deleted and restored.</summary>
public class TransactionListTransferTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction Leg(Guid accountId, bool isDebit, decimal amount = 100m) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = accountId, Type = TransactionType.Transfer,
        Amount = amount, ConvertedAmount = amount, Currency = Eur, AccountCurrencyCode = "EUR",
        ExchangeRate = 1m, IsDebit = isDebit, Description = isDebit ? "to savings" : "from main",
        TransactionDate = new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    private static async Task<(Transaction Debit, Transaction Credit)> AddTransferAsync(TestDatabase db, decimal amount = 100m)
    {
        var debit  = Leg(db.AccountId, isDebit: true, amount);
        var credit = Leg(db.SecondAccountId, isDebit: false, amount);
        Assert.True((await db.Transactions.AddTransferAsync(debit, credit)).IsSuccess);
        db.Context.ChangeTracker.Clear();
        return (debit, credit);
    }

    private static string? NameOf(TestDatabase db, Guid id) =>
        id == db.AccountId ? "Main" : id == db.SecondAccountId ? "Savings" : null;

    private sealed class Harness
    {
        public required TransactionListViewModel Vm { get; init; }
        public ViewModelBase? Overlay { get; set; }
        public List<decimal> DataChanged { get; } = [];
    }

    private static IReadOnlyList<AccountPickerItem> Pickers(TestDatabase db) =>
        [new(db.AccountId, "Main", "EUR"), new(db.SecondAccountId, "Savings", "EUR")];

    private static async Task<Harness> OpenAsync(
        TestDatabase db, Guid accountId, string name, bool withNames = true,
        Func<IReadOnlyList<AccountPickerItem>>? accountsProvider = null)
    {
        Harness? harness = null;
        var vm = new TransactionListViewModel(
            accountId, name, "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]),
            showOverlay: overlay => harness!.Overlay = overlay,
            onDataChanged: balance => { harness!.DataChanged.Add(balance); return Task.CompletedTask; },
            accountNameOf: withNames ? id => NameOf(db, id) : null,
            accountsProvider: accountsProvider);
        harness = new Harness { Vm = vm };
        await vm.LoadAsync();
        return harness;
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 100 && !await condition(); i++)
            await Task.Delay(20);
        Assert.True(await condition(), "Condition was not met in time.");
    }

    private static Task<int> CountAsync(TestDatabase db) =>
        db.Context.Set<TransactionEntity>().AsNoTracking().CountAsync();

    [Fact]
    public async Task EachLegShowsTheOtherAccount_WithTheDirectionOfTheMoney()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);

        var main    = await OpenAsync(db, db.AccountId, "Main");
        var savings = await OpenAsync(db, db.SecondAccountId, "Savings");

        var out_ = main.Vm.Transactions.Single();
        Assert.True(out_.IsTransfer);
        Assert.Equal("TRF", out_.TypeLabel);
        Assert.Equal("→ Savings", out_.TransferText);
        Assert.Equal("-100.00 EUR", out_.AmountDisplay);

        var in_ = savings.Vm.Transactions.Single();
        Assert.True(in_.IsTransfer);
        Assert.Equal("← Main", in_.TransferText);
        Assert.Equal("+100.00 EUR", in_.AmountDisplay);
    }

    [Fact]
    public async Task TheBadgeBackgroundFollowsTheDirection_LikeOtherTransactions()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);

        var main    = await OpenAsync(db, db.AccountId, "Main");
        var savings = await OpenAsync(db, db.SecondAccountId, "Savings");

        Assert.NotEqual(main.Vm.Transactions.Single().TypeBackground, savings.Vm.Transactions.Single().TypeBackground);
        Assert.NotEqual(main.Vm.Transactions.Single().AmountColor, savings.Vm.Transactions.Single().AmountColor);
    }

    [Fact]
    public async Task WithoutAnAccountNameLookup_TheTransferStillShows_ButWithoutTheName()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);

        var main = await OpenAsync(db, db.AccountId, "Main", withNames: false);

        var row = main.Vm.Transactions.Single();
        Assert.True(row.IsTransfer);
        Assert.Null(row.TransferText);
        Assert.False(row.HasTransferText);
    }

    [Fact]
    public async Task PlainTransactions_HaveNoTransferText()
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();

        var main = await OpenAsync(db, db.AccountId, "Main");

        var row = main.Vm.Transactions.Single();
        Assert.False(row.IsTransfer);
        Assert.Null(row.TransferText);
        Assert.NotNull(row.EditCommand);
    }

    [Fact]
    public async Task TransferRows_CanBeEditedAndDeleted()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);

        var main = await OpenAsync(db, db.AccountId, "Main");

        var row = main.Vm.Transactions.Single();
        Assert.NotNull(row.EditCommand);
        Assert.NotNull(row.DeleteCommand);
    }

    [Fact]
    public async Task EditingATransferRow_OpensTheTransferForm_WithBothLegs()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db, amount: 30m);
        var savings = await OpenAsync(db, db.SecondAccountId, "Savings", accountsProvider: () => Pickers(db));

        await savings.Vm.RequestEditTransactionCommand.ExecuteAsync(savings.Vm.Transactions.Single());

        var dialog = Assert.IsType<AddEditTransactionViewModel>(savings.Overlay);
        Assert.True(dialog.IsTransfer);
        Assert.Equal("Edit Transfer", dialog.Title);
        Assert.Equal(db.AccountId, dialog.SourceAccount!.Id);
        Assert.Equal(db.SecondAccountId, dialog.TargetAccount!.Id);
        Assert.Equal("30.00", dialog.AmountText);
    }

    [Fact]
    public async Task EditingATransferRow_WhoseOtherLegIsMissing_OpensNothing()
    {
        using var db = new TestDatabase();
        var orphan = Leg(db.AccountId, isDebit: true) with { LinkedTransactionId = Guid.CreateVersion7() };
        db.Context.Add(WhereIsMyMoney.Core.Mapping.TransactionMapper.ToEntity(orphan));
        await db.Context.SaveChangesAsync();
        db.Context.ChangeTracker.Clear();
        var main = await OpenAsync(db, db.AccountId, "Main", accountsProvider: () => Pickers(db));

        await main.Vm.RequestEditTransactionCommand.ExecuteAsync(main.Vm.Transactions.Single());

        Assert.Null(main.Overlay);
    }

    [Fact]
    public async Task EditingAPlainRow_StillOpensThePlainDialog()
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var main = await OpenAsync(db, db.AccountId, "Main", accountsProvider: () => Pickers(db));

        await main.Vm.RequestEditTransactionCommand.ExecuteAsync(main.Vm.Transactions.Single());

        var dialog = Assert.IsType<AddEditTransactionViewModel>(main.Overlay);
        Assert.False(dialog.IsTransfer);
        Assert.Equal("Edit Transaction", dialog.Title);
    }

    [Fact]
    public async Task TheNewTransactionDialog_GetsTheAccountList()
    {
        using var db = new TestDatabase();
        var main = await OpenAsync(db, db.AccountId, "Main", accountsProvider: () => Pickers(db));

        await main.Vm.OpenAddTransactionCommand.ExecuteAsync(null);

        var dialog = Assert.IsType<AddEditTransactionViewModel>(main.Overlay);
        Assert.Equal(["Main", "Savings"], dialog.AvailableAccounts.Select(a => a.Name));
    }

    [Fact]
    public async Task DeleteRequest_OfATransfer_AsksAboutBothLegs_NamingTheOtherAccount()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);
        var main = await OpenAsync(db, db.AccountId, "Main");

        main.Vm.RequestDeleteTransactionCommand.Execute(main.Vm.Transactions.Single());

        var confirm = Assert.IsType<ConfirmDeleteTransactionViewModel>(main.Overlay);
        Assert.Equal("Delete Transfer", confirm.Title);
        Assert.Equal("Delete transfer: -100.00 EUR from 20.11.2026? The other leg on Savings will be deleted too.", confirm.ConfirmMessage);
    }

    [Fact]
    public async Task DeleteRequest_OfACreditLeg_NamesTheSourceAccount() 
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);
        var savings = await OpenAsync(db, db.SecondAccountId, "Savings");

        savings.Vm.RequestDeleteTransactionCommand.Execute(savings.Vm.Transactions.Single());

        var confirm = Assert.IsType<ConfirmDeleteTransactionViewModel>(savings.Overlay);
        Assert.Contains("The other leg on Main will be deleted too.", confirm.ConfirmMessage);
    }

    [Fact]
    public async Task DeleteRequest_OfAPlainTransaction_KeepsTheOrdinaryWording()
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var main = await OpenAsync(db, db.AccountId, "Main");

        main.Vm.RequestDeleteTransactionCommand.Execute(main.Vm.Transactions.Single());

        var confirm = Assert.IsType<ConfirmDeleteTransactionViewModel>(main.Overlay);
        Assert.Equal("Delete Transaction", confirm.Title);
        Assert.StartsWith("Delete transaction: ", confirm.ConfirmMessage);
        Assert.DoesNotContain("other leg", confirm.ConfirmMessage);
    }

    [Fact]
    public async Task ConfirmingTheDeletion_RemovesBothLegs_FromBothAccounts()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);
        var main = await OpenAsync(db, db.AccountId, "Main");
        main.Vm.RequestDeleteTransactionCommand.Execute(main.Vm.Transactions.Single());

        ((ConfirmDeleteTransactionViewModel)main.Overlay!).ConfirmCommand.Execute(null);

        await WaitUntilAsync(async () => await CountAsync(db) == 0);
        var savings = await OpenAsync(db, db.SecondAccountId, "Savings");
        Assert.Empty(main.Vm.Transactions);
        Assert.Empty(savings.Vm.Transactions);
        Assert.Equal(0m, main.Vm.Balance);
    }

    [Fact]
    public async Task CancellingTheDeletion_KeepsBothLegs()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);
        var main = await OpenAsync(db, db.AccountId, "Main");
        main.Vm.RequestDeleteTransactionCommand.Execute(main.Vm.Transactions.Single());

        ((ConfirmDeleteTransactionViewModel)main.Overlay!).CancelCommand.Execute(null);

        Assert.Null(main.Overlay);
        Assert.Equal(2, await CountAsync(db));
    }

    [Fact]
    public async Task Undo_RestoresBothLegs_WithTheSameIdsLinksAndAmounts()
    {
        using var db = new TestDatabase();
        var (debit, credit) = await AddTransferAsync(db, amount: 42m);
        var main = await OpenAsync(db, db.AccountId, "Main");
        main.Vm.RequestDeleteTransactionCommand.Execute(main.Vm.Transactions.Single());
        ((ConfirmDeleteTransactionViewModel)main.Overlay!).ConfirmCommand.Execute(null);
        await WaitUntilAsync(async () => await CountAsync(db) == 0);

        await main.Vm.UndoDeleteCommand.ExecuteAsync(null);

        var stored = await db.Context.Set<TransactionEntity>().AsNoTracking().ToListAsync();
        Assert.Equal(2, stored.Count);
        var restoredDebit  = stored.Single(t => t.Id == debit.Id);
        var restoredCredit = stored.Single(t => t.Id == credit.Id);
        Assert.Equal(credit.Id, restoredDebit.LinkedTransactionId);
        Assert.Equal(debit.Id,  restoredCredit.LinkedTransactionId);
        Assert.Equal((db.AccountId, true, 42m),        (restoredDebit.AccountId,  restoredDebit.IsDebit,  restoredDebit.Amount));
        Assert.Equal((db.SecondAccountId, false, 42m), (restoredCredit.AccountId, restoredCredit.IsDebit, restoredCredit.Amount));
        Assert.Equal("TRF", main.Vm.Transactions.Single().TypeLabel);
    }

    [Fact]
    public async Task Undo_AfterDeletingTheCreditLeg_RestoresBothLegsWithTheRightDirections()
    {
        using var db = new TestDatabase();
        var (debit, credit) = await AddTransferAsync(db);
        var savings = await OpenAsync(db, db.SecondAccountId, "Savings");
        savings.Vm.RequestDeleteTransactionCommand.Execute(savings.Vm.Transactions.Single());
        ((ConfirmDeleteTransactionViewModel)savings.Overlay!).ConfirmCommand.Execute(null);
        await WaitUntilAsync(async () => await CountAsync(db) == 0);

        await savings.Vm.UndoDeleteCommand.ExecuteAsync(null);

        var stored = await db.Context.Set<TransactionEntity>().AsNoTracking().ToListAsync();
        Assert.True(stored.Single(t => t.Id == debit.Id).IsDebit);
        Assert.False(stored.Single(t => t.Id == credit.Id).IsDebit);
        Assert.Equal(db.AccountId, stored.Single(t => t.Id == debit.Id).AccountId);
    }

    [Fact]
    public async Task Undo_CanOnlyRestoreTheLastDeletionOnce()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);
        var main = await OpenAsync(db, db.AccountId, "Main");
        main.Vm.RequestDeleteTransactionCommand.Execute(main.Vm.Transactions.Single());
        ((ConfirmDeleteTransactionViewModel)main.Overlay!).ConfirmCommand.Execute(null);
        await WaitUntilAsync(async () => await CountAsync(db) == 0);

        await main.Vm.UndoDeleteCommand.ExecuteAsync(null);
        await main.Vm.UndoDeleteCommand.ExecuteAsync(null);

        Assert.Equal(2, await CountAsync(db));
    }

    [Fact]
    public async Task Undo_OfAPlainTransaction_StillWorks()
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var main = await OpenAsync(db, db.AccountId, "Main");
        main.Vm.RequestDeleteTransactionCommand.Execute(main.Vm.Transactions.Single());
        ((ConfirmDeleteTransactionViewModel)main.Overlay!).ConfirmCommand.Execute(null);
        await WaitUntilAsync(async () => await CountAsync(db) == 0);

        await main.Vm.UndoDeleteCommand.ExecuteAsync(null);

        Assert.Equal(1, await CountAsync(db));
    }

    [Fact]
    public async Task DataChangedCallback_IsAwaited_AfterDeleteAndUndo_WithTheNewBalance()
    {
        using var db = new TestDatabase();
        await AddTransferAsync(db);
        var balances  = new List<decimal>();
        var completed = 0;
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]),
            showOverlay: overlay => overlayHolder = overlay,
            onDataChanged: async balance => { await Task.Delay(50); balances.Add(balance); completed++; });
        await vm.LoadAsync();

        vm.RequestDeleteTransactionCommand.Execute(vm.Transactions.Single());
        ((ConfirmDeleteTransactionViewModel)overlayHolder!).ConfirmCommand.Execute(null);
        await WaitUntilAsync(() => Task.FromResult(completed == 1));
        Assert.Equal([0m], balances);

        await vm.UndoDeleteCommand.ExecuteAsync(null);

        Assert.Equal(2, completed);
        Assert.Equal([0m, -100m], balances);
    }

    private ViewModelBase? overlayHolder;
}
