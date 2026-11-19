using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

public class CounterpartyFieldViewTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Counterparty Party(string name, CounterpartyKind kind, bool archived = false) => new()
    {
        Id = Guid.CreateVersion7(), Name = name, Kind = kind, IsArchived = archived,
    };

    private sealed record Harness(Window Window, AddEditTransactionView View, AddEditTransactionViewModel Vm)
    {
        public SuggestComboBox Box => View.FindControl<SuggestionField>("CounterpartyField")!.ComboBox;

        public bool HasText(string text) =>
            View.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);

        public void Flush() => Dispatcher.UIThread.RunJobs();

        public void Press(Key key, PhysicalKey physicalKey)
        {
            Window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
            Window.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
            Flush();
        }
    }

    private static async Task<Harness> ShowAsync(Transaction? edit, params Counterparty[] counterparties)
    {
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(),
            new FakeCurrencyAgent([Eur]), editTransaction: edit,
            counterpartyAgent: new FakeCounterpartyAgent(counterparties));
        await vm.LoadAsync();
        vm.IsDetailsExpanded = true;

        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new Harness(window, view, vm);
    }

    private static Transaction Tx(TransactionType type, Guid? counterpartyId) => new()
    {
        Id = Guid.NewGuid(), AccountId = Guid.NewGuid(), Type = type, Amount = 10m, ConvertedAmount = 10m,
        Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m, CounterpartyId = counterpartyId,
        IsDebit = type == TransactionType.Expense,
        TransactionDate = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    [Fact]
    public Task Expense_ShowsThePayeeLabel_AndIncomeThePayerLabel() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, Party("Shop", CounterpartyKind.Payee), Party("Employer", CounterpartyKind.Payer));
        Assert.True(h.HasText("PAYEE"));
        Assert.False(h.HasText("PAYER"));

        h.Vm.SelectIncomeCommand.Execute(null);
        h.Flush();

        Assert.True(h.HasText("PAYER"));
        Assert.False(h.HasText("PAYEE"));
    });

    [Fact]
    public Task SwitchingType_EmptiesTheBox_AndOffersTheOtherList() => UiTest.Run(async () =>
    {
        var shop = Party("Shop", CounterpartyKind.Payee);
        var h    = await ShowAsync(Tx(TransactionType.Expense, shop.Id), shop, Party("Employer", CounterpartyKind.Payer));
        Assert.Equal("Shop", h.Box.Text);

        h.Vm.SelectIncomeCommand.Execute(null);
        h.Flush();

        Assert.True(string.IsNullOrEmpty(h.Box.Text));
        Assert.Equal(["Employer"], h.Box.Items.Cast<object>().Select(i => i.ToString()));

        h.Vm.SelectExpenseCommand.Execute(null);
        h.Flush();

        Assert.Equal("Shop", h.Box.Text);
    });

    [Fact]
    public Task Typing_FiltersTheList_AndEnterPicksTheHighlightedEntry() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, Party("Shop", CounterpartyKind.Payee), Party("Bakery", CounterpartyKind.Payee));
        h.Box.Focus();
        h.Flush();

        h.Window.KeyTextInput("Sh");
        h.Flush();
        Assert.Equal("Sh", h.Vm.CounterpartyField.Text);
        Assert.Equal(["Shop"], h.Vm.CounterpartyField.Items.Select(i => i.Name));

        h.Press(Key.Down, PhysicalKey.ArrowDown);
        Assert.Equal("Sh", h.Vm.CounterpartyField.Text);

        h.Press(Key.Return, PhysicalKey.Enter);
        Assert.Equal("Shop", h.Vm.CounterpartyField.SelectedItem?.Name);
        Assert.Equal("Shop", h.Vm.CounterpartyField.Text);
    });

    [Fact]
    public Task ArchivedCounterpartyOfTheEditedTransaction_ShowsTheHint() => UiTest.Run(async () =>
    {
        var old = Party("Old shop", CounterpartyKind.Payee, archived: true);
        var h   = await ShowAsync(Tx(TransactionType.Expense, old.Id), old);

        Assert.True(h.HasText("Archived payee"));

        h.Vm.SelectIncomeCommand.Execute(null);
        h.Flush();
        Assert.False(h.HasText("Archived payee"));
    });

    [Fact]
    public Task ClearButton_AppearsWithInput_AndEmptiesTheField() => UiTest.Run(async () =>
    {
        var shop = Party("Shop", CounterpartyKind.Payee);
        var h    = await ShowAsync(Tx(TransactionType.Expense, shop.Id), shop);
        var clear = h.View.FindControl<SuggestionField>("CounterpartyField")!
            .GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, h.Vm.CounterpartyField.ClearCommand));
        Assert.True(clear.IsEffectivelyVisible);

        h.Vm.CounterpartyField.ClearCommand.Execute(null);
        h.Flush();

        Assert.False(clear.IsEffectivelyVisible);
        Assert.True(string.IsNullOrEmpty(h.Box.Text));
    });

    [Fact]
    public Task CategoryAndCounterpartyFields_AreIndependentBoxes() => UiTest.Run(async () =>
    {
        var h = await ShowAsync(null, Party("Shop", CounterpartyKind.Payee));

        var category = h.View.FindControl<SuggestionField>("CategoryField")!.ComboBox;

        Assert.NotSame(category, h.Box);
        Assert.True(h.HasText("CATEGORY"));
    });
}
