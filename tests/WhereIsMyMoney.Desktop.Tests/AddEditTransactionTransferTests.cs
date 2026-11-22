using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The transaction dialog in Transfer mode: two accounts, a source and a target amount, two linked legs.</summary>
public class AddEditTransactionTransferTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Franc" };
    private static readonly Currency Aoa = new() { Code = "AOA", Name = "Kwanza" };
    private static readonly Currency Awg = new() { Code = "AWG", Name = "Florin" };

    private static readonly AccountPickerItem Main    = new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "Main", "EUR");
    private static readonly AccountPickerItem Savings = new(Guid.Parse("00000000-0000-0000-0000-000000000002"), "Savings", "EUR");
    private static readonly AccountPickerItem Swiss   = new(Guid.Parse("00000000-0000-0000-0000-000000000003"), "Swiss", "CHF");
    private static readonly AccountPickerItem Old     = new(Guid.Parse("00000000-0000-0000-0000-000000000004"), "Old", "EUR", IsArchived: true);
    private static readonly AccountPickerItem Angola  = new(Guid.Parse("00000000-0000-0000-0000-000000000005"), "Angola", "AOA");
    private static readonly AccountPickerItem Aruba   = new(Guid.Parse("00000000-0000-0000-0000-000000000006"), "Aruba", "AWG");

    private static readonly DateTimeOffset When = new(2026, 11, 20, 10, 30, 0, TimeSpan.Zero);

    private static IReadOnlyList<AccountPickerItem> Accounts() => [Swiss, Main, Old, Savings, Angola, Aruba];

    private sealed class Dialog
    {
        public required AddEditTransactionViewModel Vm { get; init; }
        public required FakeTransactionAgent Transactions { get; init; }
        public int Closed { get; set; }
    }

    private static readonly IReadOnlyList<Currency> AllCurrencies = [Eur, Chf, Aoa, Awg];

    private static async Task<Dialog> NewAsync(
        FakeCategoryAgent? categories = null, FakeCounterpartyAgent? counterparties = null, FakeTagAgent? tags = null)
    {
        var transactions = new FakeTransactionAgent();
        Dialog? dialog = null;
        var vm = new AddEditTransactionViewModel(
            Main.Id, "EUR", () => dialog!.Closed++, transactions, new FakeCurrencyAgent(AllCurrencies),
            categoryAgent: categories, counterpartyAgent: counterparties, tagAgent: tags,
            accountsProvider: Accounts);
        dialog = new Dialog { Vm = vm, Transactions = transactions };
        await vm.LoadAsync();
        return dialog;
    }

    private static Currency CurrencyOf(string code) => AllCurrencies.Single(c => c.Code == code);

    /// <summary>A leg as the dialog saves it: its amount in the currency of its own account, the rate on both legs.</summary>
    private static Transaction Leg(AccountPickerItem account, bool isDebit, decimal amount, decimal rate) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = account.Id, Type = TransactionType.Transfer,
        Amount = amount, ConvertedAmount = amount, Currency = CurrencyOf(account.CurrencyCode),
        AccountCurrencyCode = account.CurrencyCode, ExchangeRate = rate, IsDebit = isDebit,
        Description = "monthly", Note = "a note", Color = "#7C6AF7",
        TransactionDate = When, CreatedAt = When.AddDays(-1), UpdatedAt = When.AddDays(-1),
    };

    /// <summary>A stored transfer Main → Swiss: 100 EUR leave, 110 CHF arrive (1 EUR = 1.1 CHF).</summary>
    private static (Transaction Debit, Transaction Credit) StoredCrossCurrencyTransfer() =>
        (Leg(Main, isDebit: true, amount: 100m, rate: 1.1m), Leg(Swiss, isDebit: false, amount: 110m, rate: 1.1m));

    private static async Task<Dialog> EditAsync(Transaction opened, Transaction other, Guid? accountId = null)
    {
        var transactions = new FakeTransactionAgent();
        Dialog? dialog = null;
        var vm = new AddEditTransactionViewModel(
            accountId ?? opened.AccountId, opened.AccountCurrencyCode, () => dialog!.Closed++, transactions,
            new FakeCurrencyAgent(AllCurrencies),
            editTransaction: opened, accountsProvider: Accounts, editOtherLeg: other);
        dialog = new Dialog { Vm = vm, Transactions = transactions };
        await vm.LoadAsync();
        return dialog;
    }

    private static async Task<Dialog> NewTransferAsync(AccountPickerItem? target = null)
    {
        var d = await NewAsync();
        d.Vm.SelectTransferCommand.Execute(null);
        if (target is not null) d.Vm.TargetAccount = target;
        return d;
    }

    // ── Type buttons ────────────────────────────────────────────────────────────

    [Fact]
    public Task SelectingTransfer_SwitchesTheModeOff_IncomeAndExpense() => UiTest.Run(async () =>
    {
        var d = await NewAsync();

        d.Vm.SelectTransferCommand.Execute(null);

        Assert.True(d.Vm.IsTransfer);
        Assert.False(d.Vm.IsIncome);
        Assert.False(d.Vm.IsExpense);
        Assert.Equal("#7C6AF7", d.Vm.TransferBorder);
    });

    [Fact]
    public Task NewTransaction_AllThreeTypeButtonsWork() => UiTest.Run(async () =>
    {
        var d = await NewAsync();

        Assert.True(d.Vm.SelectIncomeCommand.CanExecute(null));
        Assert.True(d.Vm.SelectExpenseCommand.CanExecute(null));
        Assert.True(d.Vm.SelectTransferCommand.CanExecute(null));
    });

    [Fact]
    public Task EditingAPlainTransaction_DisablesTheTransferButton() => UiTest.Run(async () =>
    {
        var plain = Leg(Main, true, 10m, 1m) with { Type = TransactionType.Expense };
        var vm = new AddEditTransactionViewModel(Main.Id, "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent(AllCurrencies),
            editTransaction: plain, accountsProvider: Accounts);
        await vm.LoadAsync();

        Assert.False(vm.SelectTransferCommand.CanExecute(null));
        Assert.True(vm.SelectIncomeCommand.CanExecute(null));
        Assert.True(vm.SelectExpenseCommand.CanExecute(null));
    });

    [Fact]
    public Task EditingATransfer_LocksTheTypeButtons_AndTitlesTheDialog() => UiTest.Run(async () =>
    {
        var (debit, credit) = StoredCrossCurrencyTransfer();
        var d = await EditAsync(debit, credit);

        Assert.True(d.Vm.IsTransfer);
        Assert.False(d.Vm.SelectIncomeCommand.CanExecute(null));
        Assert.False(d.Vm.SelectExpenseCommand.CanExecute(null));
        Assert.False(d.Vm.SelectTransferCommand.CanExecute(null));
        Assert.Equal("Edit Transfer", d.Vm.Title);
    });

    // ── Accounts ────────────────────────────────────────────────────────────────

    [Fact]
    public Task Accounts_ExcludeArchivedOnes_AreSortedByName_AndTheSourceDefaultsToTheCurrentAccount() => UiTest.Run(async () =>
    {
        var d = await NewAsync();

        Assert.Equal(["Angola", "Aruba", "Main", "Savings", "Swiss"], d.Vm.AvailableAccounts.Select(a => a.Name));
        Assert.Equal(Main, d.Vm.SourceAccount);
        Assert.Null(d.Vm.TargetAccount);
    });

    [Fact]
    public Task TheTargetList_LeavesOutTheSourceAccount() => UiTest.Run(async () =>
    {
        var d = await NewAsync();

        Assert.Equal(["Angola", "Aruba", "Savings", "Swiss"], d.Vm.TargetAccounts.Select(a => a.Name));
    });

    [Fact]
    public Task ChangingTheSource_UpdatesTheTargetList_KeepingItSorted() => UiTest.Run(async () =>
    {
        var d = await NewAsync();

        d.Vm.SourceAccount = Savings;

        Assert.Equal(["Angola", "Aruba", "Main", "Swiss"], d.Vm.TargetAccounts.Select(a => a.Name));

        d.Vm.SourceAccount = Angola;

        Assert.Equal(["Aruba", "Main", "Savings", "Swiss"], d.Vm.TargetAccounts.Select(a => a.Name));
    });

    [Fact]
    public Task ChoosingTheCurrentTargetAsTheSource_ClearsTheTarget() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Savings);

        d.Vm.SourceAccount = Savings;

        Assert.Null(d.Vm.TargetAccount);
        Assert.DoesNotContain(Savings, d.Vm.TargetAccounts);
        Assert.Contains(Main, d.Vm.TargetAccounts);
    });

    [Fact]
    public Task ChangingTheSource_KeepsAnotherTargetThatWasChosen() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);

        d.Vm.SourceAccount = Savings;

        Assert.Equal(Swiss, d.Vm.TargetAccount);
    });

    [Fact]
    public Task EditingATransfer_KeepsAnArchivedAccountOfTheTransferOnTheLists() => UiTest.Run(async () =>
    {
        var debit  = Leg(Main, true,  50m, 1m);
        var credit = Leg(Old,  false, 50m, 1m);
        var d = await EditAsync(debit, credit);

        Assert.Contains(Old, d.Vm.AvailableAccounts);
        Assert.Contains(Old, d.Vm.TargetAccounts);
        Assert.Equal(Old, d.Vm.TargetAccount);
    });

    [Fact]
    public Task Save_NeedsATargetAccount() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync();
        d.Vm.AmountText = "10";

        Assert.False(d.Vm.SaveCommand.CanExecute(null));

        d.Vm.TargetAccount = Savings;
        Assert.True(d.Vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Save_IsBlocked_WhenSourceAndTargetAreTheSameAccount() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync();
        d.Vm.AmountText = "10";

        d.Vm.TargetAccount = Main; // not offered by the list, but the guard must hold anyway

        Assert.False(d.Vm.SaveCommand.CanExecute(null));
    });

    // ── Amounts and exchange rate ───────────────────────────────────────────────

    [Fact]
    public Task SameCurrency_HasASingleAmount_AndNoRate() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Savings);
        d.Vm.AmountText = "100";

        Assert.False(d.Vm.HasTwoAmounts);
        Assert.False(d.Vm.IsExchangeRateEnabled);
        Assert.Equal(1m, d.Vm.ExchangeRate);
        Assert.Null(d.Vm.ExchangeRateHint);
        Assert.Equal("100", d.Vm.TargetAmountText);
        Assert.Equal("AMOUNT (EUR)", d.Vm.AmountLabel);
    });

    [Fact]
    public Task DifferentCurrencies_HaveTwoAmounts_LabelledWithTheirCurrencies() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);

        Assert.True(d.Vm.HasTwoAmounts);
        Assert.True(d.Vm.IsExchangeRateEnabled);
        Assert.Equal("AMOUNT (EUR)", d.Vm.AmountLabel);
        Assert.Equal("AMOUNT (CHF)", d.Vm.TargetAmountLabel);
        Assert.Equal("1 EUR = 1 CHF", d.Vm.ExchangeRateHint);
    });

    [Fact]
    public Task TheTargetAmount_FollowsTheSourceAmountAndTheRate() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);

        d.Vm.ExchangeRate = 1.1m;
        d.Vm.AmountText   = "100";

        Assert.Equal("110.00", d.Vm.TargetAmountText);
        Assert.Equal("1 EUR = 1.1 CHF", d.Vm.ExchangeRateHint);
    });

    [Fact]
    public Task EditingTheTargetAmount_RecalculatesTheSourceAmount_AndKeepsTheRate() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 1.1m;
        d.Vm.AmountText   = "100";

        d.Vm.TargetAmountText = "120";

        Assert.Equal("109.09", d.Vm.AmountText);
        Assert.Equal(1.1m, d.Vm.ExchangeRate);
        Assert.Equal("120", d.Vm.TargetAmountText);
    });

    [Fact]
    public Task EditingTheRate_RecalculatesTheTargetAmount_FromTheSourceAmount() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 1.1m;
        d.Vm.AmountText   = "100";
        d.Vm.TargetAmountText = "120";   // source becomes 109.09

        d.Vm.ExchangeRate = 1.25m;

        Assert.Equal("109.09", d.Vm.AmountText);
        Assert.Equal("136.36", d.Vm.TargetAmountText);   // 109.09 × 1.25 = 136.3625
    });

    [Fact]
    public Task Amounts_AreRoundedToTwoDecimals_AwayFromZero() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 0.5m;
        d.Vm.AmountText   = "0.01";
        Assert.Equal("0.01", d.Vm.TargetAmountText);     // 0.005 → 0.01

        d.Vm.ExchangeRate     = 3m;
        d.Vm.TargetAmountText = "100";
        Assert.Equal("33.33", d.Vm.AmountText);          // 100 / 3
    });

    [Fact]
    public Task TypingInOneAmount_DoesNotReformatTheOtherOnesTextBackAndForth() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 2m;

        d.Vm.AmountText = "100";
        Assert.Equal("100", d.Vm.AmountText);            // the amount being typed is left as typed
        Assert.Equal("200.00", d.Vm.TargetAmountText);

        d.Vm.TargetAmountText = "50";
        Assert.Equal("50", d.Vm.TargetAmountText);
        Assert.Equal("25.00", d.Vm.AmountText);
    });

    [Fact]
    public Task ClearingAnAmount_ClearsTheOtherOne() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 1.1m;
        d.Vm.AmountText   = "100";

        d.Vm.AmountText = "";
        Assert.Equal(string.Empty, d.Vm.TargetAmountText);

        d.Vm.TargetAmountText = "55";
        d.Vm.TargetAmountText = "";
        Assert.Equal(string.Empty, d.Vm.AmountText);
    });

    [Fact]
    public Task ChangingTheTargetToTheSameCurrency_MirrorsTheAmount_AndResetsTheRate() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 1.1m;
        d.Vm.AmountText   = "100";

        d.Vm.TargetAccount = Savings;

        Assert.False(d.Vm.HasTwoAmounts);
        Assert.Equal(1m, d.Vm.ExchangeRate);
        Assert.Equal("100", d.Vm.TargetAmountText);
    });

    [Fact]
    public Task ChangingTheSourceCurrency_RecalculatesTheTargetAmount() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 1.1m;
        d.Vm.AmountText   = "100";

        d.Vm.SourceAccount = Aruba;          // AWG → CHF now, same rate typed before

        Assert.Equal("AMOUNT (AWG)", d.Vm.AmountLabel);
        Assert.Equal("110.00", d.Vm.TargetAmountText);
        Assert.Equal("1 AWG = 1.1 CHF", d.Vm.ExchangeRateHint);
    });

    [Fact]
    public Task TheMainCurrency_IsTheCurrencyOfTheSourceAccount() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);

        Assert.Equal("EUR", d.Vm.SelectedCurrency!.Code);

        d.Vm.SourceAccount = Aruba;
        Assert.Equal("AWG", d.Vm.SelectedCurrency!.Code);
    });

    [Fact]
    public Task Save_NeedsATargetAmountAndAPositiveRate_WhenTheCurrenciesDiffer() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.AmountText = "100";
        Assert.True(d.Vm.SaveCommand.CanExecute(null));      // rate 1 → target 100

        d.Vm.ExchangeRate = 0m;
        Assert.False(d.Vm.SaveCommand.CanExecute(null));

        d.Vm.ExchangeRate = 1.1m;
        Assert.True(d.Vm.SaveCommand.CanExecute(null));

        d.Vm.TargetAmountText = "0";
        Assert.False(d.Vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task LeavingTransferMode_RestoresTheAccountCurrency_AndTheRate() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 1.1m;
        d.Vm.SourceAccount = Aruba;

        d.Vm.SelectExpenseCommand.Execute(null);

        Assert.Equal("EUR", d.Vm.SelectedCurrency!.Code);
        Assert.Equal(1m, d.Vm.ExchangeRate);
        Assert.False(d.Vm.IsTransfer);
        Assert.False(d.Vm.HasTwoAmounts);
    });

    // ── Saving a new transfer ───────────────────────────────────────────────────

    [Fact]
    public Task Save_SameCurrency_StoresADebitAndACredit_AndClosesTheDialog() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Savings);
        d.Vm.AmountText  = "100";
        d.Vm.Description = "  monthly ";
        d.Vm.Note        = "n";
        d.Vm.Color       = "#7C6AF7";

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(d.Transactions.AddedTransfers);
        Assert.Equal((Main.Id, true, TransactionType.Transfer),    (debit.AccountId,  debit.IsDebit,  debit.Type));
        Assert.Equal((Savings.Id, false, TransactionType.Transfer), (credit.AccountId, credit.IsDebit, credit.Type));
        Assert.Equal((100m, 100m, 1m, "EUR", "EUR"), (debit.Amount,  debit.ConvertedAmount,  debit.ExchangeRate,  debit.Currency.Code,  debit.AccountCurrencyCode));
        Assert.Equal((100m, 100m, 1m, "EUR", "EUR"), (credit.Amount, credit.ConvertedAmount, credit.ExchangeRate, credit.Currency.Code, credit.AccountCurrencyCode));
        Assert.Equal(debit.TransactionDate, credit.TransactionDate);
        Assert.All(new[] { debit, credit }, t =>
        {
            Assert.Equal("monthly", t.Description);
            Assert.Equal("n", t.Note);
            Assert.Equal("#7C6AF7", t.Color);
        });
        Assert.NotEqual(debit.Id, credit.Id);
        Assert.Equal(1, d.Closed);
        Assert.Empty(d.Transactions.Added);
    });

    [Fact]
    public Task Save_BetweenCurrencies_StoresEachLegInItsOwnCurrency_WithTheRateOnBoth() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate = 1.1m;
        d.Vm.AmountText   = "100";

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(d.Transactions.AddedTransfers);
        Assert.Equal((100m, 100m, 1.1m, "EUR", "EUR"), (debit.Amount,  debit.ConvertedAmount,  debit.ExchangeRate,  debit.Currency.Code,  debit.AccountCurrencyCode));
        Assert.Equal((110m, 110m, 1.1m, "CHF", "CHF"), (credit.Amount, credit.ConvertedAmount, credit.ExchangeRate, credit.Currency.Code, credit.AccountCurrencyCode));
    });

    [Fact]
    public Task Save_WithTheTargetAmountEdited_StoresBothAmountsAsShown() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Swiss);
        d.Vm.ExchangeRate     = 1.1m;
        d.Vm.TargetAmountText = "120";

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(d.Transactions.AddedTransfers);
        Assert.Equal((109.09m, 1.1m), (debit.Amount, debit.ExchangeRate));
        Assert.Equal((120m, 1.1m),    (credit.Amount, credit.ExchangeRate));
    });

    [Fact]
    public Task Save_FromAnotherSourceAccount_UsesThatAccountAndItsCurrency() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync();
        d.Vm.AmountText    = "10";
        d.Vm.SourceAccount = Savings;
        d.Vm.TargetAccount = Swiss;
        d.Vm.ExchangeRate  = 1.5m;

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(d.Transactions.AddedTransfers);
        Assert.Equal((Savings.Id, "EUR", 10m), (debit.AccountId, debit.Currency.Code, debit.Amount));
        Assert.Equal((Swiss.Id, "CHF", 15m),   (credit.AccountId, credit.Currency.Code, credit.Amount));
    });

    [Fact]
    public Task Save_WhenTheAgentFails_ShowsTheMessage_AndKeepsTheDialogOpen() => UiTest.Run(async () =>
    {
        var d = await NewTransferAsync(Savings);
        d.Transactions.TransferError = new InvalidOperationException("A transfer needs two different accounts.");
        d.Vm.AmountText = "10";

        await d.Vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal("A transfer needs two different accounts.", d.Vm.SaveError);
        Assert.Equal(0, d.Closed);

        d.Transactions.TransferError = new Exception("db");
        await d.Vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Failed to save the transfer. Please try again.", d.Vm.SaveError);
    });

    // ── Values hidden in transfer mode never reach the data ─────────────────────

    [Fact]
    public Task HiddenValues_AreKeptForTheOtherTypes_ButNeverSavedWithATransfer() => UiTest.Run(async () =>
    {
        var categories     = new FakeCategoryAgent([]);
        var counterparties = new FakeCounterpartyAgent([]);
        var tags           = new FakeTagAgent([]);
        var d = await NewAsync(categories, counterparties, tags);
        d.Vm.AmountText = "10";
        d.Vm.CategoryField.Text     = "Food";
        d.Vm.CounterpartyField.Text = "Shop";
        d.Vm.TagsField.Input.Text   = "holiday";
        d.Vm.TagsField.Commit();
        d.Vm.TagsField.Input.Text   = "pending";

        d.Vm.SelectTransferCommand.Execute(null);
        d.Vm.TargetAccount = Savings;
        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(d.Transactions.AddedTransfers);
        Assert.All(new[] { debit, credit }, t =>
        {
            Assert.Null(t.CategoryId);
            Assert.Null(t.CounterpartyId);
            Assert.Empty(t.TagIds);
        });
        Assert.Empty(categories.Added);
        Assert.Empty(counterparties.Added);
        Assert.Empty(tags.Added);
    });

    [Fact]
    public Task HiddenValues_ComeBack_WhenSwitchingBackFromTransfer() => UiTest.Run(async () =>
    {
        var d = await NewAsync(new FakeCategoryAgent([]), new FakeCounterpartyAgent([]), new FakeTagAgent([]));
        d.Vm.CategoryField.Text     = "Food";
        d.Vm.CounterpartyField.Text = "Shop";
        d.Vm.TagsField.Input.Text   = "holiday";
        d.Vm.TagsField.Commit();

        d.Vm.SelectTransferCommand.Execute(null);
        Assert.Equal("Shop", d.Vm.CounterpartyField.Text);
        d.Vm.SelectExpenseCommand.Execute(null);

        Assert.Equal("Food", d.Vm.CategoryField.Text);
        Assert.Equal("Shop", d.Vm.CounterpartyField.Text);
        Assert.Equal(["holiday"], d.Vm.TagsField.Chips.Select(c => c.Name));
    });

    [Fact]
    public Task Payee_IsClearedWhenTheTypeChangesToTheOppositeOneAfterATransfer() => UiTest.Run(async () =>
    {
        var d = await NewAsync(counterparties: new FakeCounterpartyAgent([]));
        d.Vm.CounterpartyField.Text = "Shop";

        d.Vm.SelectTransferCommand.Execute(null);
        d.Vm.SelectIncomeCommand.Execute(null);

        // Payees and payers are separate lists, so a payee does not carry over to an income.
        Assert.Equal(string.Empty, d.Vm.CounterpartyField.Text);
        Assert.Equal("PAYER", d.Vm.CounterpartyLabel);
    });

    [Fact]
    public Task Payer_IsKeptWhenGoingToATransferAndBackToIncome() => UiTest.Run(async () =>
    {
        var d = await NewAsync(counterparties: new FakeCounterpartyAgent([]));
        d.Vm.SelectIncomeCommand.Execute(null);
        d.Vm.CounterpartyField.Text = "Employer";

        d.Vm.SelectTransferCommand.Execute(null);
        d.Vm.SelectIncomeCommand.Execute(null);

        Assert.Equal("Employer", d.Vm.CounterpartyField.Text);
        Assert.Equal("PAYER", d.Vm.CounterpartyLabel);
    });

    [Fact]
    public Task Save_AsAnExpense_StillStoresTheCategory_AfterAVisitToTransfer() => UiTest.Run(async () =>
    {
        var food = new Category { Id = Guid.CreateVersion7(), Name = "Food" };
        var d = await NewAsync(new FakeCategoryAgent([food]));
        d.Vm.AmountText = "10";
        d.Vm.CategoryField.Select(d.Vm.CategoryField.Items.Single());

        d.Vm.SelectTransferCommand.Execute(null);
        d.Vm.SelectExpenseCommand.Execute(null);
        await d.Vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(food.Id, Assert.Single(d.Transactions.Added).CategoryId);
        Assert.Empty(d.Transactions.AddedTransfers);
    });

    // ── Editing a transfer ──────────────────────────────────────────────────────

    [Fact]
    public Task Edit_FromEitherLeg_ShowsTheSameForm_WithTheStoredRate() => UiTest.Run(async () =>
    {
        var (debit, credit) = StoredCrossCurrencyTransfer();

        foreach (var (opened, other) in new[] { (debit, credit), (credit, debit) })
        {
            var d = await EditAsync(opened, other);

            Assert.Equal(Main, d.Vm.SourceAccount);
            Assert.Equal(Swiss, d.Vm.TargetAccount);
            Assert.Equal("100.00", d.Vm.AmountText);
            Assert.Equal("110.00", d.Vm.TargetAmountText);
            Assert.Equal(1.1m, d.Vm.ExchangeRate);
            Assert.True(d.Vm.HasTwoAmounts);
            Assert.Equal("1 EUR = 1.1 CHF", d.Vm.ExchangeRateHint);
            Assert.Equal("monthly", d.Vm.Description);
            Assert.Equal("a note", d.Vm.Note);
            Assert.False(d.Vm.SaveCommand.CanExecute(null));
        }
    });

    [Fact]
    public Task Edit_ShowsTheStoredRateExactly_EvenWhenItDoesNotMatchTheRoundedAmounts() => UiTest.Run(async () =>
    {
        // 120 CHF were entered with the rate 1.1: the source amount was rounded to 109.09.
        var debit  = Leg(Main,  isDebit: true,  amount: 109.09m, rate: 1.1m);
        var credit = Leg(Swiss, isDebit: false, amount: 120m,    rate: 1.1m);

        var d = await EditAsync(debit, credit);

        Assert.Equal(1.1m, d.Vm.ExchangeRate);
        Assert.Equal("109.09", d.Vm.AmountText);
        Assert.Equal("120.00", d.Vm.TargetAmountText);
    });

    [Fact]
    public Task Edit_OfATransferSavedInTheOlderFormat_WorksOutTheRateFromTheAmounts() => UiTest.Run(async () =>
    {
        // Older format: both legs carry the amount of the target currency (200 AWG); the source leg holds the
        // 100 AOA that left the account in its converted amount, with the rate in the opposite direction.
        var debit = Leg(Angola, isDebit: true, amount: 200m, rate: 0.5m) with
        {
            Currency = Awg, ConvertedAmount = 100m,
        };
        var credit = Leg(Aruba, isDebit: false, amount: 200m, rate: 1m);

        var d = await EditAsync(credit, debit);

        Assert.Equal(Angola, d.Vm.SourceAccount);
        Assert.Equal(Aruba, d.Vm.TargetAccount);
        Assert.Equal("100.00", d.Vm.AmountText);
        Assert.Equal("200.00", d.Vm.TargetAmountText);
        Assert.Equal(2m, d.Vm.ExchangeRate);
        Assert.Equal("1 AOA = 2 AWG", d.Vm.ExchangeRateHint);
    });

    [Fact]
    public Task Edit_SameCurrencyTransfer_ShowsASingleAmount() => UiTest.Run(async () =>
    {
        var d = await EditAsync(Leg(Main, true, 50m, 1m), Leg(Savings, false, 50m, 1m));

        Assert.False(d.Vm.HasTwoAmounts);
        Assert.Equal("50.00", d.Vm.AmountText);
        Assert.Equal(1m, d.Vm.ExchangeRate);
    });

    [Fact]
    public Task Edit_SavesBothLegs_WithTheirOwnIds_TheRateOnBoth_AndTheUpdatedAmounts() => UiTest.Run(async () =>
    {
        var (debit, credit) = StoredCrossCurrencyTransfer();
        var d = await EditAsync(credit, debit);
        d.Vm.ExchangeRate = 1.2m;     // the target amount follows from the source amount: 100 × 1.2

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (newDebit, newCredit) = Assert.Single(d.Transactions.UpdatedTransfers);
        Assert.Equal((debit.Id, 100m, 100m, 1.2m),  (newDebit.Id,  newDebit.Amount,  newDebit.ConvertedAmount,  newDebit.ExchangeRate));
        Assert.Equal((credit.Id, 120m, 120m, 1.2m), (newCredit.Id, newCredit.Amount, newCredit.ConvertedAmount, newCredit.ExchangeRate));
        Assert.Equal(debit.CreatedAt, newDebit.CreatedAt);
        Assert.Equal(credit.CreatedAt, newCredit.CreatedAt);
        Assert.Equal(1, d.Closed);
        Assert.Empty(d.Transactions.AddedTransfers);
    });

    [Fact]
    public Task Edit_OfAnOlderTransfer_IsSavedInTheNewFormat() => UiTest.Run(async () =>
    {
        var debit  = Leg(Angola, isDebit: true, amount: 200m, rate: 0.5m) with { Currency = Awg, ConvertedAmount = 100m };
        var credit = Leg(Aruba, isDebit: false, amount: 200m, rate: 1m);
        var d = await EditAsync(debit, credit);
        d.Vm.Description = "changed";

        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (newDebit, newCredit) = Assert.Single(d.Transactions.UpdatedTransfers);
        Assert.Equal((100m, 100m, 2m, "AOA", "AOA"), (newDebit.Amount,  newDebit.ConvertedAmount,  newDebit.ExchangeRate,  newDebit.Currency.Code,  newDebit.AccountCurrencyCode));
        Assert.Equal((200m, 200m, 2m, "AWG", "AWG"), (newCredit.Amount, newCredit.ConvertedAmount, newCredit.ExchangeRate, newCredit.Currency.Code, newCredit.AccountCurrencyCode));
    });

    [Fact]
    public Task Edit_SwappingTheAccounts_SwapsTheDirectionsOfTheLegs() => UiTest.Run(async () =>
    {
        var debit  = Leg(Main,    isDebit: true,  50m, 1m);
        var credit = Leg(Savings, isDebit: false, 50m, 1m);
        var d = await EditAsync(debit, credit);

        d.Vm.SourceAccount = Savings;
        d.Vm.TargetAccount = Main;
        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (newDebit, newCredit) = Assert.Single(d.Transactions.UpdatedTransfers);
        Assert.Equal((debit.Id, Savings.Id, true),  (newDebit.Id,  newDebit.AccountId,  newDebit.IsDebit));
        Assert.Equal((credit.Id, Main.Id, false),   (newCredit.Id, newCredit.AccountId, newCredit.IsDebit));
    });

    [Fact]
    public Task Edit_ChangingOnlyAnAccount_EnablesSave() => UiTest.Run(async () =>
    {
        var debit  = Leg(Main,    isDebit: true,  50m, 1m);
        var credit = Leg(Savings, isDebit: false, 50m, 1m);
        var d = await EditAsync(debit, credit);
        Assert.False(d.Vm.SaveCommand.CanExecute(null));

        d.Vm.TargetAccount = Swiss;

        Assert.True(d.Vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Edit_SwappingOnlyTheAccounts_InTheSameCurrency_EnablesSave() => UiTest.Run(async () =>
    {
        var debit  = Leg(Main,    isDebit: true,  50m, 1m);
        var credit = Leg(Savings, isDebit: false, 50m, 1m);
        var d = await EditAsync(debit, credit);
        Assert.False(d.Vm.SaveCommand.CanExecute(null));

        d.Vm.SourceAccount = Savings;
        d.Vm.TargetAccount = Main;

        Assert.True(d.Vm.SaveCommand.CanExecute(null));

        d.Vm.SourceAccount = Main;
        d.Vm.TargetAccount = Savings;
        Assert.False(d.Vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Edit_ChangingOnlyTheTargetAmount_EnablesSave() => UiTest.Run(async () =>
    {
        var (debit, credit) = StoredCrossCurrencyTransfer();
        var d = await EditAsync(debit, credit);
        Assert.False(d.Vm.SaveCommand.CanExecute(null));

        d.Vm.TargetAmountText = "111";

        Assert.True(d.Vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Edit_ChangingTheTargetAmountWithoutChangingTheRoundedSourceAmount_StillEnablesSave() => UiTest.Run(async () =>
    {
        var debit  = Leg(Main,  isDebit: true,  amount: 109.09m, rate: 1.1m);
        var credit = Leg(Swiss, isDebit: false, amount: 120m,    rate: 1.1m);
        var d = await EditAsync(debit, credit);
        Assert.False(d.Vm.SaveCommand.CanExecute(null));

        d.Vm.TargetAmountText = "120.001";    // 120.001 ÷ 1.1 still rounds to 109.09

        Assert.Equal("109.09", d.Vm.AmountText);
        Assert.True(d.Vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task Edit_ChangingOnlyTheRate_EnablesSave_AndUpdatesTheRateOnBothLegs() => UiTest.Run(async () =>
    {
        var (debit, credit) = StoredCrossCurrencyTransfer();
        var d = await EditAsync(debit, credit);

        d.Vm.ExchangeRate = 1.2m;
        Assert.True(d.Vm.SaveCommand.CanExecute(null));
        await d.Vm.SaveCommand.ExecuteAsync(null);

        var (newDebit, newCredit) = Assert.Single(d.Transactions.UpdatedTransfers);
        Assert.Equal(1.2m, newDebit.ExchangeRate);
        Assert.Equal(1.2m, newCredit.ExchangeRate);
    });

    [Fact]
    public Task Edit_TheRateIsPreservedWhenOpenedFromTheTargetAccountsList() => UiTest.Run(async () =>
    {
        var (debit, credit) = StoredCrossCurrencyTransfer();

        var d = await EditAsync(credit, debit, accountId: Swiss.Id);

        Assert.Equal(1.1m, d.Vm.ExchangeRate);
        Assert.Equal("100.00", d.Vm.AmountText);
    });
}
