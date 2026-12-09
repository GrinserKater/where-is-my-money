using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// When the list of transactions is reloaded (#71): closing the window of a transaction without saving loads nothing, and a change
/// replaces the rows in one step (one "Reset"), not one by one.
/// </summary>
public class TransactionListReloadTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private sealed class Session(TransactionListViewModel page, Func<ViewModelBase?> overlay, Func<int> refreshed, List<NotifyCollectionChangedAction> changes)
    {
        public TransactionListViewModel Page => page;
        public ViewModelBase? Overlay => overlay();
        /// <summary>How many times the balances of the sidebar were asked to be refreshed.</summary>
        public int Refreshed => refreshed();
        /// <summary>The notifications that the list of rows raised since <see cref="ForgetChanges"/>.</summary>
        public List<NotifyCollectionChangedAction> Changes => changes;
        public void ForgetChanges() => changes.Clear();
        public AddEditTransactionViewModel Dialog => Assert.IsType<AddEditTransactionViewModel>(Overlay);
    }

    private static void Seed(TestDatabase db, int count)
    {
        var start = new DateTimeOffset(2020, 1, 1, 8, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < count; i++)
        {
            var date = start.AddHours(i * 5);
            db.Context.Add(new TransactionEntity
            {
                Id = Guid.CreateVersion7(), AccountId = db.AccountId, Type = "Expense", Amount = 10m + i, ConvertedAmount = 10m + i,
                CurrencyCode = "EUR", AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
                TransactionDate = date, TransactionDateTicks = date.UtcTicks, CreatedAt = date, UpdatedAt = date, Description = $"Row {i:D5}",
            });
        }
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
    }

    private static async Task<Session> OpenAsync(TestDatabase db, int count, bool load = true, bool withAccounts = false)
    {
        Seed(db, count);
        ViewModelBase? overlay = null;
        var refreshed = 0;
        var page = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]),
            showOverlay: o => overlay = o,
            onDataChanged: _ => { refreshed++; return Task.CompletedTask; },
            accountsProvider: () => withAccounts
                ? [new AccountPickerItem(db.AccountId, "Main", "EUR", false), new AccountPickerItem(db.SecondAccountId, "Savings", "EUR", false)]
                : []);
        var changes = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)page.Transactions).CollectionChanged += (_, e) => changes.Add(e.Action);
        if (load) await page.LoadAsync();
        return new Session(page, () => overlay, () => refreshed, changes);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 150 && !condition(); i++)
            await Task.Delay(20);
        Assert.True(condition(), "Condition was not met in time.");
    }

    // ── Closing the window without saving ───────────────────────────────────────────────

    [Fact]
    public async Task Cancel_OfTheAddWindow_LoadsNothing_AndDoesNotTouchTheList()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 50);
        var rows = s.Page.Transactions.ToList();
        s.ForgetChanges();
        await s.Page.OpenAddTransactionCommand.ExecuteAsync(null);

        s.Dialog.CancelCommand.Execute(null);
        await Task.Delay(300);

        Assert.Null(s.Overlay);
        Assert.Empty(s.Changes);
        Assert.Equal(rows.Count, s.Page.Transactions.Count);
        Assert.True(rows.SequenceEqual(s.Page.Transactions, ReferenceEqualityComparer.Instance));
        Assert.Equal(0, s.Refreshed);
    }

    [Fact]
    public async Task Cancel_OfTheEditWindow_LoadsNothing_AndDoesNotTouchTheList()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 50);
        var rows = s.Page.Transactions.ToList();
        s.ForgetChanges();
        await s.Page.RequestEditTransactionCommand.ExecuteAsync(s.Page.Transactions[3]);

        s.Dialog.Description = "changed but not saved";
        s.Dialog.CancelCommand.Execute(null);
        await Task.Delay(300);

        Assert.Empty(s.Changes);
        Assert.True(rows.SequenceEqual(s.Page.Transactions, ReferenceEqualityComparer.Instance));
        Assert.Equal(0, s.Refreshed);
    }

    [Fact]
    public Task Escape_ClosesTheWindow_AndDoesNotTouchTheList() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        Seed(db, 40);
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        var row = vm.Groups.SelectMany(g => g.Accounts).Single(r => r.Id == db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);
        var rows = page.Transactions.ToList();
        var changes = new List<NotifyCollectionChangedAction>();
        ((INotifyCollectionChanged)page.Transactions).CollectionChanged += (_, e) => changes.Add(e.Action);
        await page.OpenAddTransactionCommand.ExecuteAsync(null);

        vm.CloseOverlayCommand.Execute(null);
        await Task.Delay(300);

        Assert.Null(vm.ActiveOverlay);
        Assert.Empty(changes);
        Assert.True(rows.SequenceEqual(page.Transactions, ReferenceEqualityComparer.Instance));
    });

    // ── A change replaces the rows in one step ──────────────────────────────────────────

    [Fact]
    public async Task SavingANewTransaction_ReplacesTheRowsInOneStep_AndRefreshesTheBalancesOnce()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 50);
        s.ForgetChanges();
        await s.Page.OpenAddTransactionCommand.ExecuteAsync(null);

        s.Dialog.AmountText = "12.34";
        s.Dialog.Description = "A new one";
        await s.Dialog.SaveCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => s.Refreshed == 1);

        Assert.Null(s.Overlay);
        Assert.Equal([NotifyCollectionChangedAction.Reset], s.Changes);
        Assert.Equal(51, s.Page.Transactions.Count);
        Assert.Contains(s.Page.Transactions, r => r.OriginalTransaction.Description == "A new one" && r.OriginalTransaction.Amount == 12.34m);
        Assert.Equal(1, s.Refreshed);
    }

    [Fact]
    public async Task SavingATransfer_ReplacesTheRowsInOneStep_AndRefreshesTheBalancesOnce()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 50, withAccounts: true);
        s.ForgetChanges();
        await s.Page.OpenAddTransactionCommand.ExecuteAsync(null);

        var dialog = s.Dialog;
        dialog.SelectedType   = TransactionType.Transfer;
        dialog.SourceAccount  = dialog.AvailableAccounts.Single(a => a.Id == db.AccountId);
        dialog.TargetAccount  = dialog.AvailableAccounts.Single(a => a.Id == db.SecondAccountId);
        dialog.AmountText     = "40";
        await dialog.SaveCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => s.Refreshed == 1);

        Assert.Null(s.Overlay);
        Assert.True(dialog.IsSaved);
        Assert.Equal([NotifyCollectionChangedAction.Reset], s.Changes);
        Assert.Equal(51, s.Page.Transactions.Count);
        Assert.Contains(s.Page.Transactions, r => r.OriginalTransaction.Type == TransactionType.Transfer);
    }

    [Fact]
    public async Task SavingAnEditedTransaction_ReplacesTheRowsInOneStep_AndKeepsTheFilters()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 50);
        s.Page.FilterExpense = true;
        var count = s.Page.Transactions.Count;
        s.ForgetChanges();
        await s.Page.RequestEditTransactionCommand.ExecuteAsync(s.Page.Transactions[2]);

        s.Dialog.Description = "Edited";
        await s.Dialog.SaveCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => s.Refreshed == 1);

        Assert.Equal([NotifyCollectionChangedAction.Reset], s.Changes);
        Assert.Equal(count, s.Page.Transactions.Count);
        Assert.Contains(s.Page.Transactions, r => r.OriginalTransaction.Description == "Edited");
        Assert.True(s.Page.FilterExpense);   // an edit does not start the search and the filters over
    }

    [Fact]
    public async Task ANewTransaction_StartsTheSearchOver_AsBefore()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 20);
        s.Page.SearchText = "Row 0000";
        await s.Page.OpenAddTransactionCommand.ExecuteAsync(null);

        s.Dialog.AmountText = "5";
        await s.Dialog.SaveCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => s.Refreshed == 1);

        Assert.Equal(string.Empty, s.Page.SearchText);
        Assert.Equal(21, s.Page.Transactions.Count);
    }

    [Fact]
    public async Task DeletingATransaction_ReplacesTheRowsInOneStep_AndUndoingItAgain()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 50);
        s.ForgetChanges();

        s.Page.RequestDeleteTransactionCommand.Execute(s.Page.Transactions[4]);
        Assert.IsType<ConfirmDeleteTransactionViewModel>(s.Overlay).ConfirmCommand.Execute(null);
        await WaitUntilAsync(() => s.Page.Transactions.Count == 49 && s.Refreshed == 1);

        Assert.Equal([NotifyCollectionChangedAction.Reset], s.Changes);

        s.ForgetChanges();
        await s.Page.UndoDeleteCommand.ExecuteAsync(null);

        Assert.Equal(50, s.Page.Transactions.Count);
        Assert.Equal([NotifyCollectionChangedAction.Reset], s.Changes);
        Assert.Equal(2, s.Refreshed);
    }

    [Fact]
    public async Task TheReloadAfterAnImport_ReplacesTheRowsInOneStep()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 30);
        Seed(db, 5);   // five more transactions appear in the database, as an import adds them
        s.ForgetChanges();

        await s.Page.ReloadAfterImportAsync();

        Assert.Equal(35, s.Page.Transactions.Count);
        Assert.Equal([NotifyCollectionChangedAction.Reset], s.Changes);
        Assert.Equal(1, s.Refreshed);
    }

    [Fact]
    public async Task TheFirstLoad_FillsTheListInOneStep()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 80, load: false);

        await s.Page.LoadAsync();

        Assert.Equal(80, s.Page.Transactions.Count);
        Assert.Equal([NotifyCollectionChangedAction.Reset], s.Changes);
    }

    [Fact]
    public async Task ALoadThatFindsNothingNew_StillReplacesTheRowsInOneStep()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 25);
        s.ForgetChanges();

        await s.Page.LoadAsync();

        Assert.Equal(25, s.Page.Transactions.Count);
        Assert.Equal([NotifyCollectionChangedAction.Reset], s.Changes);
    }

    // ── The search keeps working the way it did ─────────────────────────────────────────

    [Fact]
    public async Task TypingInTheSearch_StillKeepsTheRowsThatStay_WithoutAReset()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 60);
        var before = s.Page.Transactions.ToList();
        s.ForgetChanges();

        s.Page.SearchText = "Row 0001";

        Assert.True(s.Page.Transactions.Count is > 0 and < 60);
        Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, s.Changes);
        Assert.All(s.Page.Transactions, r => Assert.Contains(r, before));   // the same rows, not new ones
    }

    [Fact]
    public async Task ClearingTheSearch_BringsTheRowsBack_InOrder()
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 60);
        var before = s.Page.Transactions.ToList();
        s.Page.SearchText = "Row 0001";

        s.Page.SearchText = string.Empty;

        Assert.True(before.SequenceEqual(s.Page.Transactions, ReferenceEqualityComparer.Instance));
    }

    // ── The scroll position stays ───────────────────────────────────────────────────────

    [Fact]
    public Task AReload_KeepsThePositionOfTheScroll() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var s = await OpenAsync(db, 500);
        var view   = new TransactionListView { DataContext = s.Page };
        new Window { Content = view, Width = 1000, Height = 800 }.Show();
        for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
        var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().Single(c => c.Name == "TransactionScroll");
        scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
        for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();
        var offset = scroll.Offset.Y;
        Assert.True(offset > 1000);

        await s.Page.LoadAsync();
        for (var i = 0; i < 6; i++) Dispatcher.UIThread.RunJobs();

        Assert.Equal(offset, scroll.Offset.Y, 1.0);
        Assert.Equal(500, s.Page.Transactions.Count);
    });
}
