using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The colour of a transaction as the tinted background of its row.</summary>
public class TransactionRowColorTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction Tx(string? color, string? description = null, bool isDebit = true) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = Guid.NewGuid(),
        Type = isDebit ? TransactionType.Expense : TransactionType.Income,
        Amount = 10m, ConvertedAmount = 10m, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m,
        IsDebit = isDebit, Color = color, Description = description,
        TransactionDate = new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    private static string Expected(string color) => ColorTint.Blend("#1A1A24", color, 0.12);

    // ── The row view model ──────────────────────────────────────────────────────

    [Fact]
    public void WithoutAColour_TheRowKeepsTheDefaultBackground()
    {
        var row = new TransactionRowViewModel(Tx(null), "EUR");

        Assert.Equal("#1A1A24", row.RowBackground);
        Assert.Equal(TransactionRowViewModel.DefaultRowBackground, row.RowBackground);
    }

    [Fact]
    public void WithAColour_TheRowBackgroundIsTheColourMixedIntoTheDefault()
    {
        var row = new TransactionRowViewModel(Tx("#EF5350"), "EUR");

        Assert.Equal(Expected("#EF5350"), row.RowBackground);
        Assert.NotEqual("#1A1A24", row.RowBackground);
        Assert.Equal(0.12, TransactionRowViewModel.RowTintStrength);
    }

    [Fact]
    public void EveryPaletteColour_GivesItsOwnRowBackground()
    {
        var backgrounds = ColorPalette.Colors.Select(c => new TransactionRowViewModel(Tx(c), "EUR").RowBackground).ToList();

        Assert.Equal(backgrounds.Count, backgrounds.Distinct().Count());
    }

    [Fact]
    public void AnUnreadableColour_FallsBackToTheDefaultBackground()
    {
        Assert.Equal("#1A1A24", new TransactionRowViewModel(Tx("oops"), "EUR").RowBackground);
    }

    [Fact]
    public void TheColourDoesNotChangeTheBadgeOrTheAmountColours()
    {
        var plain   = new TransactionRowViewModel(Tx(null), "EUR");
        var colored = new TransactionRowViewModel(Tx("#4CAF50"), "EUR");

        Assert.Equal(plain.TypeColor, colored.TypeColor);
        Assert.Equal(plain.TypeBackground, colored.TypeBackground);
        Assert.Equal(plain.AmountColor, colored.AmountColor);
    }

    // ── The list ────────────────────────────────────────────────────────────────

    private static async Task<(TransactionListView View, TransactionListViewModel Vm)> ShowListAsync(TestDatabase db, Guid accountId, string name)
    {
        var vm = new TransactionListViewModel(
            accountId, name, "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]), showOverlay: _ => { });
        await vm.LoadAsync();
        var view = new TransactionListView { DataContext = vm };
        new Window { Content = view, Width = 900, Height = 700 }.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, vm);
    }

    private static Color BackgroundOf(TransactionListView view, TransactionRowViewModel row)
    {
        var border = view.GetVisualDescendants().OfType<Border>()
            .Single(b => b.Classes.Contains("txRow") && ReferenceEquals(b.DataContext, row));
        return Assert.IsAssignableFrom<ISolidColorBrush>(border.Background).Color;
    }

    private static async Task AddAsync(TestDatabase db, string? color, string description)
    {
        var tx = Tx(color, description) with { AccountId = db.AccountId };
        Assert.True((await db.Transactions.AddAsync(tx)).IsSuccess);
        db.Context.ChangeTracker.Clear();
    }

    [Fact]
    public Task TheListRows_ShowTheirColour_AndRowsWithoutOneTheDefaultBackground() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, null, "plain");
        await AddAsync(db, "#4CAF50", "green");
        await AddAsync(db, "#EF5350", "red");

        var (view, vm) = await ShowListAsync(db, db.AccountId, "Main");

        Assert.Equal(Color.Parse("#1A1A24"), BackgroundOf(view, vm.Transactions.Single(r => r.Description == "plain")));
        Assert.Equal(Color.Parse(Expected("#4CAF50")), BackgroundOf(view, vm.Transactions.Single(r => r.Description == "green")));
        Assert.Equal(Color.Parse(Expected("#EF5350")), BackgroundOf(view, vm.Transactions.Single(r => r.Description == "red")));
    });

    [Fact]
    public Task BothLegsOfATransfer_ShowTheSharedColour() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        Transaction Leg(Guid account, bool debit) => Tx("#7C6AF7", "transfer", debit) with
        {
            AccountId = account, Type = TransactionType.Transfer, IsDebit = debit,
        };
        Assert.True((await db.Transactions.AddTransferAsync(Leg(db.AccountId, true), Leg(db.SecondAccountId, false))).IsSuccess);
        db.Context.ChangeTracker.Clear();

        var (mainView, main)       = await ShowListAsync(db, db.AccountId, "Main");
        var (savingsView, savings) = await ShowListAsync(db, db.SecondAccountId, "Savings");

        Assert.Equal(Color.Parse(Expected("#7C6AF7")), BackgroundOf(mainView, main.Transactions.Single()));
        Assert.Equal(Color.Parse(Expected("#7C6AF7")), BackgroundOf(savingsView, savings.Transactions.Single()));
    });

    // ── The dialog ──────────────────────────────────────────────────────────────

    private static AddEditTransactionViewModel EditDialog(Transaction tx, FakeTransactionAgent agent) =>
        new(tx.AccountId, "EUR", () => { }, agent, new FakeCurrencyAgent([Eur]), editTransaction: tx);

    [Fact]
    public Task Edit_AddingAColour_EnablesSave_AndSavesIt() => UiTest.Run(async () =>
    {
        var agent = new FakeTransactionAgent();
        var vm = EditDialog(Tx(null), agent);
        await vm.LoadAsync();
        Assert.False(vm.SaveCommand.CanExecute(null));

        vm.Color = "#F5C542";
        Assert.True(vm.SaveCommand.CanExecute(null));
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("#F5C542", Assert.Single(agent.Updated).Color);
    });

    [Fact]
    public Task Edit_RemovingTheColour_EnablesSave_AndSavesNone() => UiTest.Run(async () =>
    {
        var agent = new FakeTransactionAgent();
        var vm = EditDialog(Tx("#F5C542"), agent);
        await vm.LoadAsync();
        Assert.False(vm.SaveCommand.CanExecute(null));

        vm.Color = null;
        Assert.True(vm.SaveCommand.CanExecute(null));
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(Assert.Single(agent.Updated).Color);
    });

    [Fact]
    public Task Edit_PickingTheSameColourAgain_DoesNotEnableSave() => UiTest.Run(async () =>
    {
        var vm = EditDialog(Tx("#F5C542"), new FakeTransactionAgent());
        await vm.LoadAsync();

        vm.Color = "#F5C542";

        Assert.False(vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task NewTransaction_SavesTheChosenColour() => UiTest.Run(async () =>
    {
        var agent = new FakeTransactionAgent();
        var vm = new AddEditTransactionViewModel(Guid.NewGuid(), "EUR", () => { }, agent, new FakeCurrencyAgent([Eur]));
        await vm.LoadAsync();
        vm.AmountText = "10";
        vm.Color      = "#5B8CF5";

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("#5B8CF5", Assert.Single(agent.Added).Color);
    });

    [Fact]
    public Task ChangingTheColourInTheDialog_ChangesTheRowAfterSaving_AndRemovingItRestoresTheDefault() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, null, "row");
        var list = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]), showOverlay: _ => { });
        await list.LoadAsync();
        Assert.Equal("#1A1A24", list.Transactions.Single().RowBackground);

        var dialog = new AddEditTransactionViewModel(
            db.AccountId, "EUR", () => { }, db.Transactions, new FakeCurrencyAgent([Eur]),
            editTransaction: list.Transactions.Single().OriginalTransaction);
        await dialog.LoadAsync();
        dialog.Color = "#EF5350";
        await dialog.SaveCommand.ExecuteAsync(null);
        await list.LoadAsync();
        Assert.Equal(Expected("#EF5350"), list.Transactions.Single().RowBackground);

        var again = new AddEditTransactionViewModel(
            db.AccountId, "EUR", () => { }, db.Transactions, new FakeCurrencyAgent([Eur]),
            editTransaction: list.Transactions.Single().OriginalTransaction);
        await again.LoadAsync();
        again.Color = null;
        await again.SaveCommand.ExecuteAsync(null);
        await list.LoadAsync();
        Assert.Equal("#1A1A24", list.Transactions.Single().RowBackground);
    });
}
