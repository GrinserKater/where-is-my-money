using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// Editing a transaction in a currency other than the account's currency keeps its exchange rate (#42).
/// The dialog is opened the way the app opens it, with the list of accounts, because setting the source account
/// from that list used to reset the rate to 1.
/// </summary>
public class AddEditTransactionForeignCurrencyEditTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Franc" };

    private static readonly AccountPickerItem Swiss = new(Guid.Parse("00000000-0000-0000-0000-000000000003"), "Swiss", "CHF");
    private static readonly AccountPickerItem Main  = new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "Main", "EUR");

    private static readonly AccountPickerItem Savings = new(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Savings", "EUR");

    private static IReadOnlyList<AccountPickerItem> Accounts() => [Swiss, Main, Savings];

    private static readonly DateTimeOffset When = new(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);

    /// <summary>A transaction of the Swiss (CHF) account, entered in EUR with the given rate.</summary>
    private static Transaction Foreign(
        TransactionType type = TransactionType.Expense, decimal amount = 40m, decimal rate = 0.95m, Currency? currency = null) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = Swiss.Id, Type = type,
        Amount = amount, ConvertedAmount = amount * rate, Currency = currency ?? Eur,
        AccountCurrencyCode = "CHF", ExchangeRate = rate, IsDebit = type == TransactionType.Expense,
        Description = "dinner", TransactionDate = When, CreatedAt = When, UpdatedAt = When,
    };

    private static async Task<(AddEditTransactionViewModel Vm, FakeTransactionAgent Agent)> EditAsync(Transaction tx)
    {
        var agent = new FakeTransactionAgent();
        var vm = new AddEditTransactionViewModel(
            Swiss.Id, "CHF", () => { }, agent, new FakeCurrencyAgent([Eur, Chf]),
            editTransaction: tx, accountsProvider: Accounts);
        await vm.LoadAsync();
        return (vm, agent);
    }

    // ── What the dialog shows ────────────────────────────────────────────────────────────

    [Fact]
    public Task AnExpenseInAForeignCurrency_ShowsItsStoredRate_AndTheAmountInTheAccountCurrency() => UiTest.Run(async () =>
    {
        var (vm, _) = await EditAsync(Foreign(TransactionType.Expense));

        Assert.Equal("EUR", vm.SelectedCurrency!.Code);
        Assert.Equal(0.95m, vm.ExchangeRate);
        Assert.True(vm.IsExchangeRateEnabled);
        Assert.Equal("38.00 CHF", vm.AccountAmountDisplay);
    });

    [Fact]
    public Task AnIncomeInAForeignCurrency_ShowsItsStoredRate_AndTheAmountInTheAccountCurrency() => UiTest.Run(async () =>
    {
        var (vm, _) = await EditAsync(Foreign(TransactionType.Income, amount: 200m, rate: 1.0734m));

        Assert.Equal(1.0734m, vm.ExchangeRate);
        Assert.Equal("214.68 CHF", vm.AccountAmountDisplay);
    });

    [Fact]
    public Task OpeningWithoutChanges_LeavesSaveDisabled() => UiTest.Run(async () =>
    {
        var (vm, _) = await EditAsync(Foreign());

        Assert.False(vm.SaveCommand.CanExecute(null));
    });

    // ── What is saved ────────────────────────────────────────────────────────────────────

    [Fact]
    public Task ChangingOnlyTheDescription_KeepsTheRateAndTheConvertedAmount() => UiTest.Run(async () =>
    {
        var (vm, agent) = await EditAsync(Foreign());

        vm.Description = "dinner with friends";
        await vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(agent.Updated);
        Assert.Equal(40m, saved.Amount);
        Assert.Equal(0.95m, saved.ExchangeRate);
        Assert.Equal(38m, saved.ConvertedAmount);
        Assert.Equal("EUR", saved.Currency.Code);
        Assert.Equal("CHF", saved.AccountCurrencyCode);
    });

    [Fact]
    public Task ChangingOtherFields_KeepsTheRateAndTheConvertedAmount() => UiTest.Run(async () =>
    {
        var (vm, agent) = await EditAsync(Foreign(TransactionType.Income, amount: 200m, rate: 1.0734m));

        vm.Note  = "a note";
        vm.Color = "#7C6AF7";
        vm.SelectedDate = vm.SelectedDate!.Value.AddDays(-1);
        await vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(agent.Updated);
        Assert.Equal(1.0734m, saved.ExchangeRate);
        Assert.Equal(214.68m, saved.ConvertedAmount);
    });

    [Fact]
    public Task ChangingTheAmount_RecalculatesTheConvertedAmountWithTheStoredRate() => UiTest.Run(async () =>
    {
        var (vm, agent) = await EditAsync(Foreign());

        vm.AmountText = "50";
        Assert.Equal("47.50 CHF", vm.AccountAmountDisplay);
        await vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(agent.Updated);
        Assert.Equal(50m, saved.Amount);
        Assert.Equal(0.95m, saved.ExchangeRate);
        Assert.Equal(47.5m, saved.ConvertedAmount);
    });

    [Fact]
    public Task ChangingTheRate_RecalculatesTheConvertedAmountWithTheNewRate() => UiTest.Run(async () =>
    {
        var (vm, agent) = await EditAsync(Foreign());

        vm.ExchangeRate = 0.9m;
        Assert.Equal("36.00 CHF", vm.AccountAmountDisplay);
        await vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(agent.Updated);
        Assert.Equal(0.9m, saved.ExchangeRate);
        Assert.Equal(36m, saved.ConvertedAmount);
    });

    [Fact]
    public Task ARateWithMoreThanFourDecimals_IsKeptUnrounded() => UiTest.Run(async () =>
    {
        var (vm, agent) = await EditAsync(Foreign(rate: 0.951234m));
        Assert.Equal(0.951234m, vm.ExchangeRate);

        vm.Description = "changed";
        await vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(agent.Updated);
        Assert.Equal(0.951234m, saved.ExchangeRate);
        Assert.Equal(38.04936m, saved.ConvertedAmount);
    });

    // ── Other cases keep working ─────────────────────────────────────────────────────────

    [Fact]
    public Task ATransactionInTheAccountCurrency_HasTheRateOne_AndNoRateField() => UiTest.Run(async () =>
    {
        var (vm, agent) = await EditAsync(Foreign(rate: 1m, currency: Chf));

        Assert.Equal("CHF", vm.SelectedCurrency!.Code);
        Assert.Equal(1m, vm.ExchangeRate);
        Assert.False(vm.IsExchangeRateEnabled);

        vm.Description = "changed";
        await vm.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(agent.Updated);
        Assert.Equal(1m, saved.ExchangeRate);
        Assert.Equal(40m, saved.ConvertedAmount);
    });

    [Fact]
    public Task ChoosingTheAccountCurrency_InTheDialog_ResetsTheRateToOne() => UiTest.Run(async () =>
    {
        var (vm, agent) = await EditAsync(Foreign());

        vm.SelectedCurrency = Chf;

        Assert.Equal(1m, vm.ExchangeRate);
        Assert.False(vm.IsExchangeRateEnabled);
        await vm.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(agent.Updated);
        Assert.Equal(1m, saved.ExchangeRate);
        Assert.Equal(40m, saved.ConvertedAmount);
    });

    [Fact]
    public Task ANewTransaction_StartsWithTheRateOne_AndKeepsTheRateTheUserEnters() => UiTest.Run(async () =>
    {
        var agent = new FakeTransactionAgent();
        var vm = new AddEditTransactionViewModel(
            Swiss.Id, "CHF", () => { }, agent, new FakeCurrencyAgent([Eur, Chf]), accountsProvider: Accounts);
        await vm.LoadAsync();
        Assert.Equal(1m, vm.ExchangeRate);
        Assert.False(vm.IsExchangeRateEnabled);

        vm.SelectedCurrency = Eur;
        vm.ExchangeRate     = 0.9m;
        vm.AmountText       = "10";
        await vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(agent.Added);
        Assert.Equal(0.9m, saved.ExchangeRate);
        Assert.Equal(9m, saved.ConvertedAmount);
    });

    [Fact]
    public Task ATransfer_LosesItsRate_WhenTheSourceAccountGetsTheCurrencyOfTheTarget() => UiTest.Run(async () =>
    {
        var vm = new AddEditTransactionViewModel(
            Swiss.Id, "CHF", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur, Chf]), accountsProvider: Accounts);
        await vm.LoadAsync();
        vm.SelectTransferCommand.Execute(null);
        vm.SourceAccount = Swiss;
        vm.TargetAccount = Main;
        Assert.True(vm.HasTwoAmounts);
        vm.ExchangeRate = 1.1m;

        vm.SourceAccount = Savings;   // EUR → EUR: no conversion any more

        Assert.False(vm.HasTwoAmounts);
        Assert.Equal(1m, vm.ExchangeRate);
    });

    // ── The rate field of the dialog ─────────────────────────────────────────────────────

    [Fact]
    public Task TheRateField_ShowsTheWholeRate_AndNeitherShowingNorFocusingTheFieldRoundsIt() => UiTest.Run(async () =>
    {
        var agent = new FakeTransactionAgent();
        var vm = new AddEditTransactionViewModel(
            Swiss.Id, "CHF", () => { }, agent, new FakeCurrencyAgent([Eur, Chf]),
            editTransaction: Foreign(rate: 0.951234m), accountsProvider: Accounts);
        await vm.LoadAsync();
        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var boxes = view.GetVisualDescendants().OfType<TextBox>().ToList();
        // The rate box of a transfer shows the same number, but it is hidden for a plain transaction.
        // Showing the rate with four decimals only would write that rounded text back into the rate.
        var rate  = Assert.Single(boxes, b => b.Text == "0.951234" && b.IsEffectivelyVisible);

        Assert.Equal(0.951234m, vm.ExchangeRate);   // after showing the dialog

        rate.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0.951234m, vm.ExchangeRate);   // after entering the field

        boxes.First(b => b != rate && b.IsEffectivelyVisible && b.IsEnabled).Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0.951234m, vm.ExchangeRate);   // after leaving the field
        vm.Description = "changed";
        await vm.SaveCommand.ExecuteAsync(null);
        var saved = Assert.Single(agent.Updated);
        Assert.Equal(0.951234m, saved.ExchangeRate);
        Assert.Equal(38.04936m, saved.ConvertedAmount);
    });

    [Theory]
    [InlineData("0.95", "0.9500")]
    [InlineData("1", "1.0000")]
    [InlineData("1.0734", "1.0734")]
    [InlineData("0.12345", "0.12345")]
    [InlineData("0.1234567890123456789012345678", "0.1234567890123456789012345678")]
    public Task TheRateField_ShowsAtLeastFourDecimals_AndMoreOnlyWhenTheRateHasThem(string rate, string shown) => UiTest.Run(async () =>
    {
        var vm = new AddEditTransactionViewModel(
            Swiss.Id, "CHF", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur, Chf]),
            editTransaction: Foreign(rate: decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture)),
            accountsProvider: Accounts);
        await vm.LoadAsync();
        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var box = view.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && b.Text == shown);
        Assert.Equal(decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture), vm.ExchangeRate);
        Assert.NotNull(box);
    });
}
