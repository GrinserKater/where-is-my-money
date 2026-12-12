using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The exchange rate fields of the transaction dialog (#79), the one of a plain transaction and the one of a transfer between accounts
/// of different currencies. An empty text is a normal state while someone types, so it must not show an exception message; while the
/// text is no valid rate (a number greater than 0) nothing can be saved, and leaving the field brings back the last valid rate.
/// </summary>
public class ExchangeRateFieldTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Franc" };

    private static readonly AccountPickerItem Main    = new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "Main", "EUR");
    private static readonly AccountPickerItem Savings = new(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Savings", "EUR");
    private static readonly AccountPickerItem Swiss   = new(Guid.Parse("00000000-0000-0000-0000-000000000003"), "Swiss", "CHF");

    private static IReadOnlyList<AccountPickerItem> Accounts() => [Main, Savings, Swiss];

    private static readonly DateTimeOffset When = new(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);

    /// <summary>A number written the way the box of the current culture writes it (the boxes read and show numbers by the culture).</summary>
    private static string Num(string invariant) =>
        invariant.Replace(".", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);

    private sealed record Dialog(Window Window, AddEditTransactionView View, AddEditTransactionViewModel Vm, bool Transfer)
    {
        public T Find<T>(string name) where T : Control => View.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        /// <summary>The rate box of a plain transaction or of a transfer.</summary>
        public TextBox Rate => Find<TextBox>(Transfer ? "TransferRateBox" : "ExchangeRateBox");

        public TextBox Amount => Find<TextBox>("AmountBox");

        public static void Flush() => Dispatcher.UIThread.RunJobs();

        public void SetRate(string text)
        {
            Rate.Text = text;
            Flush();
        }

        /// <summary>Puts the focus into the rate box and then somewhere else, as the user does with the Tab key.</summary>
        public void EnterAndLeaveRate(string? text)
        {
            Rate.Focus();
            Flush();
            if (text is not null)
                SetRate(text);
            Amount.Focus();
            Flush();
        }

        public bool HasError => DataValidationErrors.GetHasErrors(Rate);

        public bool CanSave => Vm.SaveCommand.CanExecute(null);

        /// <summary>What depends on the rate, as it is shown now: the amount in the account currency of a plain transaction, the target amount of a transfer.</summary>
        public string Dependent => Transfer ? Find<TextBox>("TargetAmountBox").Text ?? "" : Vm.AccountAmountDisplay;
    }

    /// <summary>
    /// A new plain transaction in CHF on a EUR account, or a new transfer from the EUR account to the CHF one: 10 or 100 of the main
    /// currency at the rate 0.95, ready to be saved. With an edited transaction, that one opens as it is stored.
    /// </summary>
    private static async Task<Dialog> ShowAsync(bool transfer, Transaction? edit = null, Transaction? other = null)
    {
        var account = edit is not null && !transfer ? Swiss : Main;
        var vm = new AddEditTransactionViewModel(
            account.Id, account.CurrencyCode, () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur, Chf]),
            new FakeCategoryAgent([]), editTransaction: edit, counterpartyAgent: new FakeCounterpartyAgent([]),
            tagAgent: new FakeTagAgent([]), accountsProvider: Accounts, editOtherLeg: other);
        await vm.LoadAsync();

        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Dialog.Flush();
        var d = new Dialog(window, view, vm, transfer);

        if (edit is null)
        {
            if (transfer)
            {
                vm.SelectTransferCommand.Execute(null);
                d.Find<ComboBox>("TargetAccountBox").SelectedItem = Swiss;
                d.Amount.Text = "100";
            }
            else
            {
                vm.SelectedCurrency = Chf;
                d.Amount.Text = "10";
            }
            d.SetRate(Num("0.95"));
        }
        return d;
    }

    private static Transaction Foreign(decimal rate) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = Swiss.Id, Type = TransactionType.Expense,
        Amount = 40m, ConvertedAmount = 40m * rate, Currency = Eur,
        AccountCurrencyCode = "CHF", ExchangeRate = rate, IsDebit = true,
        Description = "dinner", TransactionDate = When, CreatedAt = When, UpdatedAt = When,
    };

    private static Transaction Leg(AccountPickerItem account, bool isDebit, decimal amount, decimal rate) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = account.Id, Type = TransactionType.Transfer,
        Amount = amount, ConvertedAmount = amount, Currency = account.CurrencyCode == "CHF" ? Chf : Eur,
        AccountCurrencyCode = account.CurrencyCode, ExchangeRate = rate, IsDebit = isDebit,
        TransactionDate = When, CreatedAt = When, UpdatedAt = When,
    };

    private static Task<Dialog> ShowStoredAsync(bool transfer, decimal rate) =>
        transfer
            ? ShowAsync(true, Leg(Swiss, isDebit: false, amount: 100m * rate, rate: rate), Leg(Main, isDebit: true, amount: 100m, rate: rate))
            : ShowAsync(false, Foreign(rate));

    public static TheoryData<bool, string> InvalidRates()
    {
        var data = new TheoryData<bool, string>();
        foreach (var transfer in new[] { false, true })
            foreach (var text in new[] { "", " ", "abc", "0", "0.0", "-1", "1.2.3" })
                data.Add(transfer, text);
        return data;
    }

    public static TheoryData<bool, string> TextsThatAreNoRate()
    {
        var data = new TheoryData<bool, string>();
        foreach (var transfer in new[] { false, true })
            foreach (var text in new[] { "", "abc", "0", "-1" })
                data.Add(transfer, text);
        return data;
    }

    // ── An empty or invalid text ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TheFieldWithAValidRate_ShowsNoError_AndTheDialogCanBeSaved(bool transfer) => UiTest.Run(async () =>
    {
        var d = await ShowAsync(transfer);

        Assert.False(d.HasError);
        Assert.True(d.CanSave);
        Assert.Equal(0.95m, d.Vm.ExchangeRate);
        Assert.Equal(transfer ? "95.00" : Num("9.50") + " EUR", d.Dependent);
    });

    [Theory]
    [MemberData(nameof(InvalidRates))]
    public Task AnEmptyOrInvalidText_ShowsNoError_DisablesSave_AndShowsNoWrongValue(bool transfer, string text) => UiTest.Run(async () =>
    {
        var d = await ShowAsync(transfer);
        Assert.True(d.CanSave);

        d.SetRate(text);

        Assert.False(d.HasError);
        Assert.False(d.CanSave);
        Assert.Equal(0m, d.Vm.ExchangeRate);
        Assert.Equal(text, d.Rate.Text);                   // the text stays as typed while the field has the focus
        Assert.Equal(transfer ? "" : Num("0.00") + " EUR", d.Dependent);
        Assert.Null(d.Vm.ExchangeRateHint);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AValidRate_AfterAnInvalidOne_ShowsTheAmountsAgain_AndEnablesSave(bool transfer) => UiTest.Run(async () =>
    {
        var d = await ShowAsync(transfer);
        d.SetRate("");

        d.SetRate(Num("1.25"));

        Assert.False(d.HasError);
        Assert.True(d.CanSave);
        Assert.Equal(1.25m, d.Vm.ExchangeRate);
        Assert.Equal(transfer ? "125.00" : Num("12.50") + " EUR", d.Dependent);
    });

    // ── Leaving the field ────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(TextsThatAreNoRate))]
    public Task LeavingTheFieldWithNoRate_BringsBackTheLastValidRate(bool transfer, string text) => UiTest.Run(async () =>
    {
        var d = await ShowAsync(transfer);

        d.EnterAndLeaveRate(text);

        Assert.Equal(Num("0.9500"), d.Rate.Text);
        Assert.Equal(0.95m, d.Vm.ExchangeRate);
        Assert.False(d.HasError);
        Assert.True(d.CanSave);
        Assert.Equal(transfer ? "95.00" : Num("9.50") + " EUR", d.Dependent);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LeavingTheFieldWithAValidRate_KeepsIt(bool transfer) => UiTest.Run(async () =>
    {
        var d = await ShowAsync(transfer);

        d.EnterAndLeaveRate(Num("1.5"));

        Assert.Equal(1.5m, d.Vm.ExchangeRate);
        Assert.True(d.CanSave);
        Assert.Equal(transfer ? "150.00" : Num("15.00") + " EUR", d.Dependent);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TheLastValidRate_IsTheOneBeforeTheInvalidText_NotTheFirstOne(bool transfer) => UiTest.Run(async () =>
    {
        var d = await ShowAsync(transfer);
        d.Rate.Focus();
        Dialog.Flush();
        d.SetRate(Num("1.1"));
        d.SetRate(Num("1.2"));
        d.SetRate("");

        d.Amount.Focus();
        Dialog.Flush();

        Assert.Equal(Num("1.2000"), d.Rate.Text);
        Assert.Equal(1.2m, d.Vm.ExchangeRate);
    });

    // ── Typing ───────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TypingARate_CharacterByCharacter_NeverRewritesTheText(bool transfer) => UiTest.Run(async () =>
    {
        var d = await ShowAsync(transfer);
        d.Rate.Focus();
        d.Rate.SelectAll();
        Dialog.Flush();

        var typed = "";
        foreach (var c in Num("0.95"))
        {
            d.Window.KeyTextInput(c.ToString());
            Dialog.Flush();
            typed += c;
            Assert.Equal(typed, d.Rate.Text);
            Assert.False(d.HasError);
        }

        Assert.Equal(0.95m, d.Vm.ExchangeRate);
        Assert.True(d.CanSave);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ARateWithManyDecimals_IsKeptWhole(bool transfer) => UiTest.Run(async () =>
    {
        var d = await ShowAsync(transfer);

        d.EnterAndLeaveRate(Num("0.951234"));

        Assert.Equal(0.951234m, d.Vm.ExchangeRate);
        Assert.Equal(Num("0.951234"), d.Rate.Text);
    });

    [Fact]
    public Task ALeftEmptyField_OfANewDialog_ShowsTheRateOne() => UiTest.Run(async () =>
    {
        var vm = new AddEditTransactionViewModel(
            Main.Id, "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur, Chf]),
            new FakeCategoryAgent([]), counterpartyAgent: new FakeCounterpartyAgent([]),
            tagAgent: new FakeTagAgent([]), accountsProvider: Accounts);
        await vm.LoadAsync();
        vm.SelectedCurrency = Chf;
        var view   = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Dialog.Flush();
        var d = new Dialog(window, view, vm, Transfer: false);

        d.EnterAndLeaveRate("");

        Assert.Equal(1m, vm.ExchangeRate);
        Assert.Equal(Num("1.0000"), d.Rate.Text);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TheRate_IsReadAndShown_ByTheCultureOfTheSystem(bool transfer) => UiTest.Run(async () =>
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
        try
        {
            var d = await ShowAsync(transfer);            // the rate 0.95 is typed as "0,95"
            Assert.Equal(0.95m, d.Vm.ExchangeRate);

            d.EnterAndLeaveRate("");

            Assert.Equal("0,9500", d.Rate.Text);
            Assert.Equal(0.95m, d.Vm.ExchangeRate);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    });

    [Fact]
    public Task ARateThatIsNotUsed_NeverBlocksSaving() => UiTest.Run(async () =>
    {
        var d = await ShowAsync(false);
        d.Vm.SelectedCurrency = Eur;                      // the account currency: the rate is not used and its box is disabled
        Dialog.Flush();
        Assert.False(d.Vm.IsExchangeRateEnabled);
        Assert.True(d.CanSave);

        d.Vm.ExchangeRateText = "abc";

        Assert.Equal(0m, d.Vm.ExchangeRate);
        Assert.True(d.CanSave);
    });

    // ── What was there before ────────────────────────────────────────────────────────────

    [Fact]
    public Task ChangingTheCurrencyBackToTheAccountCurrency_PutsTheRateOneBackInTheBox() => UiTest.Run(async () =>
    {
        var d = await ShowAsync(false);

        d.Vm.SelectedCurrency = Eur;
        Dialog.Flush();

        Assert.Equal(1m, d.Vm.ExchangeRate);
        Assert.Equal(Num("1.0000"), d.Rate.Text);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AnEditedTransaction_ShowsItsStoredRate_AndGetsItBackAfterAnEmptyField(bool transfer) => UiTest.Run(async () =>
    {
        var d = await ShowStoredAsync(transfer, 1.1m);
        Assert.Equal(Num("1.1000"), d.Rate.Text);

        d.EnterAndLeaveRate("");

        Assert.Equal(Num("1.1000"), d.Rate.Text);
        Assert.Equal(1.1m, d.Vm.ExchangeRate);
        Assert.False(d.HasError);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AnEditedTransaction_WithAnEmptyRateField_CannotBeSaved(bool transfer) => UiTest.Run(async () =>
    {
        var d = await ShowStoredAsync(transfer, 1.1m);
        d.Rate.Focus();
        Dialog.Flush();

        d.SetRate("");

        Assert.False(d.CanSave);
        Assert.False(d.HasError);
    });
}
