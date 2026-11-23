using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

public class TransferRowViewTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction Leg(Guid accountId, bool isDebit, string? description) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = accountId, Type = TransactionType.Transfer,
        Amount = 100m, ConvertedAmount = 100m, Currency = Eur, AccountCurrencyCode = "EUR",
        ExchangeRate = 1m, IsDebit = isDebit, Description = description,
        TransactionDate = new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    /// <summary>The text of a block, also when it is made of several runs.</summary>
    private static string? TextOf(TextBlock block) =>
        block.Text ?? (block.Inlines is { Count: > 0 } ? string.Concat(block.Inlines.OfType<Run>().Select(r => r.Text)) : null);

    private static List<TextBlock> VisibleTexts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();

    private static async Task<(TransactionListView View, TransactionListViewModel Vm)> ShowListAsync(
        TestDatabase db, Guid accountId, string name)
    {
        var vm = new TransactionListViewModel(
            accountId, name, "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]),
            showOverlay: _ => { },
            accountNameOf: id => id == db.AccountId ? "Main" : id == db.SecondAccountId ? "Savings" : null);
        await vm.LoadAsync();
        var view   = new TransactionListView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, vm);
    }

    [Fact]
    public Task TransferRow_ShowsTheTransferBadge_TheDirectionAndTheOtherAccount() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.Transactions.AddTransferAsync(Leg(db.AccountId, true, "monthly"), Leg(db.SecondAccountId, false, "monthly"));
        db.Context.ChangeTracker.Clear();

        var (mainView, _)    = await ShowListAsync(db, db.AccountId, "Main");
        var (savingsView, _) = await ShowListAsync(db, db.SecondAccountId, "Savings");

        var main = VisibleTexts(mainView).Select(TextOf).ToList();
        Assert.Contains("TRF", main);
        Assert.Contains("→ Savings", main);
        Assert.Contains("monthly", main);
        Assert.Contains("-100.00 EUR", main);

        var savings = VisibleTexts(savingsView).Select(TextOf).ToList();
        Assert.Contains("TRF", savings);
        Assert.Contains("← Main", savings);
        Assert.Contains("+100.00 EUR", savings);
    });

    [Fact]
    public Task TransferWithoutADescription_StillShowsTheOtherAccount() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.Transactions.AddTransferAsync(Leg(db.AccountId, true, null), Leg(db.SecondAccountId, false, null));
        db.Context.ChangeTracker.Clear();

        var (view, _) = await ShowListAsync(db, db.AccountId, "Main");

        Assert.Contains("→ Savings", VisibleTexts(view).Select(TextOf));
    });

    [Fact]
    public Task PlainRow_ShowsNoTransferText() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();

        var (view, _) = await ShowListAsync(db, db.AccountId, "Main");

        var texts = VisibleTexts(view).Select(TextOf).ToList();
        Assert.DoesNotContain("TRF", texts);
        Assert.DoesNotContain(VisibleTexts(view), t => t.Name == "TransferText");
    });

    [Fact]
    public Task DeleteConfirmation_OfATransfer_ShowsItsOwnTitleAndTheOtherAccount() => UiTest.Run(() =>
    {
        var vm = new ConfirmDeleteTransactionViewModel("-100.00 EUR", "20.11.2026", () => { }, () => { },
            isTransfer: true, otherAccountName: "Savings");
        var view   = new ConfirmDeleteTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 500, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var texts = VisibleTexts(view).Select(TextOf).ToList();
        Assert.Contains("Delete Transfer", texts);
        Assert.Contains("Delete transfer: -100.00 EUR from 20.11.2026? The other leg on Savings will be deleted too.", texts);
        return Task.CompletedTask;
    });

    [Fact]
    public Task DeleteConfirmation_OfAPlainTransaction_KeepsTheOldTitle() => UiTest.Run(() =>
    {
        var vm = new ConfirmDeleteTransactionViewModel("-5.00 EUR", "20.11.2026", () => { }, () => { });
        var view   = new ConfirmDeleteTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 500, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("Delete Transaction", VisibleTexts(view).Select(TextOf));
        return Task.CompletedTask;
    });
}
