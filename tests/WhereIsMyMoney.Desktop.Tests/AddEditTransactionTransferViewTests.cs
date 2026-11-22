using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

public class AddEditTransactionTransferViewTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Franc" };

    private static readonly AccountPickerItem Main    = new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "Main", "EUR");
    private static readonly AccountPickerItem Savings = new(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Savings", "EUR");
    private static readonly AccountPickerItem Swiss   = new(Guid.Parse("00000000-0000-0000-0000-000000000003"), "Swiss", "CHF");

    private static IReadOnlyList<AccountPickerItem> Accounts() => [Main, Savings, Swiss];

    private sealed record Harness(Window Window, AddEditTransactionView View, AddEditTransactionViewModel Vm)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public bool Visible(string name) =>
            View.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

        public bool HasText(string text) =>
            View.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text && t.IsEffectivelyVisible);

        public void Flush() => Dispatcher.UIThread.RunJobs();
    }

    private static async Task<Harness> ShowAsync(Transaction? edit = null, Transaction? other = null)
    {
        var vm = new AddEditTransactionViewModel(
            Main.Id, "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur, Chf]),
            new FakeCategoryAgent([]), editTransaction: edit, counterpartyAgent: new FakeCounterpartyAgent([]),
            tagAgent: new FakeTagAgent([]), accountsProvider: Accounts, editOtherLeg: other);
        await vm.LoadAsync();
        vm.IsDetailsExpanded = true;

        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new Harness(window, view, vm);
    }

    private static Transaction Leg(AccountPickerItem account, bool isDebit, decimal amount, decimal rate) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = account.Id, Type = TransactionType.Transfer,
        Amount = amount, ConvertedAmount = amount, Currency = account.CurrencyCode == "CHF" ? Chf : Eur,
        AccountCurrencyCode = account.CurrencyCode, ExchangeRate = rate, IsDebit = isDebit,
        TransactionDate = new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    [Fact]
    public Task NewTransaction_ShowsThreeTypeButtons_AndNoTransferFieldsYet() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();

        Assert.True(h.HasText("Income"));
        Assert.True(h.HasText("Expense"));
        Assert.True(h.HasText("Transfer"));
        Assert.False(h.Visible("TransferAccounts"));
        Assert.False(h.Visible("TransferConversion"));
        Assert.True(h.Visible("PlainCurrencyRow"));
        Assert.True(h.Visible("CurrencyBox"));
        Assert.True(h.Visible("CounterpartyField"));
        Assert.True(h.Visible("CategoryField"));
        Assert.True(h.Visible("TagsFieldView"));
    });

    [Fact]
    public Task SelectingTransfer_ShowsTheAccounts_AndHidesPayeeCategoryTagsAndTheCurrencyRow() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();

        h.Vm.SelectTransferCommand.Execute(null);
        h.Flush();

        Assert.True(h.Visible("TransferAccounts"));
        Assert.False(h.Visible("CounterpartyField"));
        Assert.False(h.Visible("CategoryField"));
        Assert.False(h.Visible("TagsFieldView"));
        Assert.False(h.Visible("PlainCurrencyRow"));
        Assert.False(h.Visible("AccountAmountHint"));
        Assert.False(h.Visible("TransferConversion"));
        Assert.True(h.HasText("FROM ACCOUNT"));
        Assert.True(h.HasText("TO ACCOUNT"));
        Assert.True(h.HasText("AMOUNT (EUR)"));
    });

    [Fact]
    public Task TheTargetList_OffersEveryAccountExceptTheSource_WithNameAndCurrency() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();
        h.Vm.SelectTransferCommand.Execute(null);
        h.Flush();

        var source = h.Find<ComboBox>("SourceAccountBox");
        var target = h.Find<ComboBox>("TargetAccountBox");

        Assert.Equal(["Main — EUR", "Savings — EUR", "Swiss — CHF"], source.Items.Cast<object>().Select(i => i.ToString()));
        Assert.Equal(["Savings — EUR", "Swiss — CHF"], target.Items.Cast<object>().Select(i => i.ToString()));
        Assert.Equal(Main, source.SelectedItem);
        Assert.Null(target.SelectedItem);
    });

    [Fact]
    public Task ChangingTheSource_UpdatesTheTargetListInTheView() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();
        h.Vm.SelectTransferCommand.Execute(null);
        h.Find<ComboBox>("TargetAccountBox").SelectedItem = Swiss;
        h.Flush();

        h.Find<ComboBox>("SourceAccountBox").SelectedItem = Savings;
        h.Flush();

        var target = h.Find<ComboBox>("TargetAccountBox");
        Assert.Equal(["Main — EUR", "Swiss — CHF"], target.Items.Cast<object>().Select(i => i.ToString()));
        Assert.Equal(Swiss, target.SelectedItem);
    });

    [Fact]
    public Task TargetInTheSameCurrency_KeepsASingleAmount_AndNoRate() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();
        h.Vm.SelectTransferCommand.Execute(null);

        h.Find<ComboBox>("TargetAccountBox").SelectedItem = Savings;
        h.Flush();

        Assert.False(h.Visible("TransferConversion"));
        Assert.False(h.Visible("PlainCurrencyRow"));
    });

    [Fact]
    public Task TargetInAnotherCurrency_ShowsBothAmounts_TheRate_AndTheHint() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();
        h.Vm.SelectTransferCommand.Execute(null);

        h.Find<ComboBox>("TargetAccountBox").SelectedItem = Swiss;
        h.Flush();

        Assert.True(h.Visible("TransferConversion"));
        Assert.True(h.HasText("AMOUNT (EUR)"));
        Assert.True(h.HasText("AMOUNT (CHF)"));
        Assert.True(h.HasText("EXCHANGE RATE"));
        Assert.True(h.HasText("1 EUR = 1 CHF"));
        Assert.True(h.Find<TextBox>("TransferRateBox").IsEffectivelyEnabled);
    });

    [Fact]
    public Task TypingTheSourceAmount_FillsTheTargetAmountBox() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();
        h.Vm.SelectTransferCommand.Execute(null);
        h.Find<ComboBox>("TargetAccountBox").SelectedItem = Swiss;
        h.Find<TextBox>("TransferRateBox").Text = "1.1";
        h.Flush();

        h.Find<TextBox>("AmountBox").Text = "100";
        h.Flush();

        Assert.Equal("110.00", h.Find<TextBox>("TargetAmountBox").Text);
        Assert.True(h.HasText("1 EUR = 1.1 CHF"));
    });

    [Fact]
    public Task TypingTheTargetAmount_FillsTheSourceAmountBox_AndKeepsTheRate() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();
        h.Vm.SelectTransferCommand.Execute(null);
        h.Find<ComboBox>("TargetAccountBox").SelectedItem = Swiss;
        h.Find<TextBox>("TransferRateBox").Text = "1.1";
        h.Find<TextBox>("AmountBox").Text = "100";
        h.Flush();

        h.Find<TextBox>("TargetAmountBox").Text = "120";
        h.Flush();

        Assert.Equal("109.09", h.Find<TextBox>("AmountBox").Text);
        Assert.Equal(1.1m, h.Vm.ExchangeRate);
        Assert.True(h.HasText("1 EUR = 1.1 CHF"));
    });

    [Fact]
    public Task ChangingTheRate_RecalculatesTheTargetAmountBox() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();
        h.Vm.SelectTransferCommand.Execute(null);
        h.Find<ComboBox>("TargetAccountBox").SelectedItem = Swiss;
        h.Find<TextBox>("AmountBox").Text = "100";
        h.Flush();

        h.Find<TextBox>("TransferRateBox").Text = "1.25";
        h.Flush();

        Assert.Equal("125.00", h.Find<TextBox>("TargetAmountBox").Text);
        Assert.Equal("100", h.Find<TextBox>("AmountBox").Text);
    });

    [Fact]
    public Task SwitchingBackToExpense_ShowsTheUsualFieldsAgain() => UiTest.Run(async () =>
    {
        var h = await ShowAsync();
        h.Vm.SelectTransferCommand.Execute(null);
        h.Find<ComboBox>("TargetAccountBox").SelectedItem = Swiss;
        h.Flush();

        h.Vm.SelectExpenseCommand.Execute(null);
        h.Flush();

        Assert.False(h.Visible("TransferAccounts"));
        Assert.False(h.Visible("TransferConversion"));
        Assert.True(h.Visible("PlainCurrencyRow"));
        Assert.True(h.Visible("CounterpartyField"));
        Assert.True(h.Visible("CategoryField"));
        Assert.True(h.Visible("TagsFieldView"));
        Assert.True(h.Visible("CurrencyBox"));
        Assert.True(h.Visible("AccountAmountHint"));
        Assert.True(h.HasText("AMOUNT"));
    });

    [Fact]
    public Task EditingATransfer_ShowsTheTransferForm_WithAllTypeButtonsLocked() => UiTest.Run(async () =>
    {
        var debit  = Leg(Main,  isDebit: true,  amount: 100m, rate: 1.1m);
        var credit = Leg(Swiss, isDebit: false, amount: 110m, rate: 1.1m);
        var h = await ShowAsync(credit, debit);

        Assert.True(h.Visible("TransferAccounts"));
        Assert.True(h.Visible("TransferConversion"));
        Assert.False(h.Visible("CounterpartyField"));
        Assert.False(h.Visible("CategoryField"));
        Assert.False(h.Visible("TagsFieldView"));
        Assert.False(h.Find<Button>("TransferButton").IsEffectivelyEnabled);
        Assert.True(h.HasText("Edit Transfer"));
        Assert.Equal(Main, h.Find<ComboBox>("SourceAccountBox").SelectedItem);
        Assert.Equal(Swiss, h.Find<ComboBox>("TargetAccountBox").SelectedItem);
        Assert.Equal("100.00", h.Find<TextBox>("AmountBox").Text);
        Assert.Equal("110.00", h.Find<TextBox>("TargetAmountBox").Text);
        Assert.True(h.HasText("1 EUR = 1.1 CHF"));
        var typeButtons = h.View.GetVisualDescendants().OfType<Button>()
            .Where(b => ReferenceEquals(b.Command, h.Vm.SelectIncomeCommand) || ReferenceEquals(b.Command, h.Vm.SelectExpenseCommand));
        Assert.All(typeButtons, b => Assert.False(b.IsEffectivelyEnabled));
    });

    [Fact]
    public Task EditingAPlainTransaction_DisablesOnlyTheTransferButton() => UiTest.Run(async () =>
    {
        var plain = Leg(Main, isDebit: true, amount: 10m, rate: 1m) with { Type = TransactionType.Expense };
        var h = await ShowAsync(plain);

        Assert.False(h.Find<Button>("TransferButton").IsEffectivelyEnabled);
        Assert.False(h.Visible("TransferAccounts"));
        var income = h.View.GetVisualDescendants().OfType<Button>().Single(b => ReferenceEquals(b.Command, h.Vm.SelectIncomeCommand));
        Assert.True(income.IsEffectivelyEnabled);
    });
}
