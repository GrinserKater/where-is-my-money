using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class TransactionEditorTransferTests
{
    private static readonly AccountChoice Main    = new(Guid.NewGuid(), "Main", "CHF");
    private static readonly AccountChoice Savings = new(Guid.NewGuid(), "Savings", "EUR");
    private static readonly AccountChoice Wallet  = new(Guid.NewGuid(), "Wallet", "CHF");
    private static readonly AccountChoice Old     = new(Guid.NewGuid(), "Old", "CHF", IsArchived: true);

    private sealed class Setup
    {
        public PagedTransactionAgent Transactions   { get; } = new();
        public NamesOfCategories     Categories     { get; } = new();
        public NamesOfCounterparties Counterparties { get; } = new();
        public FakeTagAgent          Tags           { get; } = new();
        public FakeCurrencyAgent     Currencies     { get; } = new()
        {
            Currencies = [new Currency { Code = "CHF", Name = "Swiss franc" }, new Currency { Code = "EUR", Name = "Euro" }],
        };

        public int Saved   { get; private set; }
        public int Deleted { get; private set; }

        public TransactionEditorViewModel Editor(Transaction? edit = null, Transaction? otherLeg = null, AccountChoice? opened = null) => new(
            (opened ?? Main).Id, (opened ?? Main).CurrencyCode, Transactions, Categories, Counterparties, Tags, Currencies,
            [Wallet, Savings, Main, Old], () => Saved++, () => { }, edit, () => Deleted++, otherLeg);

        public async Task<TransactionEditorViewModel> Loaded(Transaction? edit = null, Transaction? otherLeg = null, AccountChoice? opened = null)
        {
            var editor = Editor(edit, otherLeg, opened);
            await editor.LoadCommand.ExecuteAsync(null);
            return editor;
        }

        /// <summary>A loaded form of a new transfer from Main to the given account, with an amount.</summary>
        public async Task<TransactionEditorViewModel> Ready(AccountChoice target, string amount = "100")
        {
            var editor = await Loaded();
            editor.SelectTransferCommand.Execute(null);
            editor.TargetAccount = editor.TargetAccounts.Single(a => a.Id == target.Id);
            editor.AmountText    = amount;
            return editor;
        }
    }

    private static Transaction Leg(AccountChoice account, bool isDebit, decimal amount, decimal rate = 1m) => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = account.Id,
        Type                = TransactionType.Transfer,
        Amount              = amount,
        ConvertedAmount     = amount,
        Currency            = new Currency { Code = account.CurrencyCode, Name = account.CurrencyCode },
        AccountCurrencyCode = account.CurrencyCode,
        ExchangeRate        = rate,
        Description         = "to savings",
        Note                = "monthly",
        IsDebit             = isDebit,
        TransactionDate     = new DateTimeOffset(2026, 3, 15, 10, 30, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 3, 15))),
        CreatedAt           = new DateTimeOffset(2026, 3, 15, 11, 0, 0, TimeSpan.Zero),
        Color               = "#7C6AF7",
    };

    /// <summary>The two legs of a transfer, linked to each other: (debit, credit).</summary>
    private static (Transaction Debit, Transaction Credit) Transfer(AccountChoice from, AccountChoice to, decimal amount, decimal received, decimal rate = 1m)
    {
        var debit  = Leg(from, true, amount, rate);
        var credit = Leg(to, false, received, rate);
        return (debit with { LinkedTransactionId = credit.Id }, credit with { LinkedTransactionId = debit.Id });
    }

    // ── Choosing the type and the accounts ──────────────────────────────────────────────

    [Fact]
    public async Task ANewForm_CanBeSwitchedToATransfer_FromTheAccountItWasOpenedOn()
    {
        var editor = await new Setup().Loaded();
        Assert.True(editor.SelectTransferCommand.CanExecute(null));

        editor.SelectTransferCommand.Execute(null);

        Assert.True(editor.IsTransfer);
        Assert.False(editor.IsIncome);
        Assert.False(editor.IsExpense);
        Assert.Same(Main, editor.SourceAccount);
        Assert.Null(editor.TargetAccount);
        Assert.Equal("New Transaction", editor.Title);
    }

    [Fact]
    public async Task TheAccountsOfATransfer_AreThoseThatAreNotArchived_AndTheTargetsAreWithoutTheSource()
    {
        var editor = await new Setup().Loaded();

        Assert.Equal(["Main", "Savings", "Wallet"], editor.AvailableAccounts.Select(a => a.Name));
        Assert.Equal(["Savings", "Wallet"], editor.TargetAccounts.Select(a => a.Name));
    }

    [Fact]
    public async Task ChoosingTheTargetAsTheSource_EmptiesTheTarget_AndTheOldSourceIsOfferedAsATarget()
    {
        var editor = await new Setup().Loaded();
        editor.SelectTransferCommand.Execute(null);
        editor.TargetAccount = Wallet;

        editor.SourceAccount = Wallet;

        Assert.Null(editor.TargetAccount);
        Assert.Equal(["Main", "Savings"], editor.TargetAccounts.Select(a => a.Name));   // Main came back, in its place by name
    }

    [Fact]
    public async Task TheCurrencyOfATransfer_IsThatOfItsSourceAccount_AndABackSwitchPutsTheAccountsBack()
    {
        var editor = await new Setup().Loaded();
        editor.SelectTransferCommand.Execute(null);

        editor.SourceAccount = Savings;
        Assert.Equal("EUR", editor.SelectedCurrency!.Code);
        Assert.Equal("EUR", editor.CurrencyCode);
        Assert.False(editor.IsForeign);

        editor.SelectExpenseCommand.Execute(null);

        Assert.Equal("CHF", editor.SelectedCurrency!.Code);
        Assert.Equal(1m, editor.ExchangeRate);
    }

    [Fact]
    public async Task WhatWasTypedInTheCounterpartyField_StaysWhileTheTransferIsVisited()
    {
        var setup = new Setup();
        setup.Counterparties.Counterparties = [new Counterparty { Id = Guid.NewGuid(), Name = "Shop", Kind = CounterpartyKind.Payee }];
        var editor = await setup.Loaded();
        editor.CounterpartyField.Text = "Shop";

        editor.SelectTransferCommand.Execute(null);
        editor.SelectExpenseCommand.Execute(null);

        Assert.Equal("Shop", editor.CounterpartyField.Text);
    }

    [Fact]
    public async Task ATransfer_CannotBeSaved_UntilItHasATargetAndAnAmount()
    {
        var editor = await new Setup().Loaded();
        editor.SelectTransferCommand.Execute(null);
        editor.AmountText = "10";
        Assert.False(editor.SaveCommand.CanExecute(null));   // no target

        editor.TargetAccount = Wallet;
        Assert.True(editor.SaveCommand.CanExecute(null));

        editor.AmountText = "0";
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    // ── The amounts ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task BetweenTwoAccountsOfTheSameCurrency_ThereIsOneAmount_AndNoRate()
    {
        var editor = await new Setup().Ready(Wallet, "12,5");

        Assert.False(editor.HasTwoAmounts);
        Assert.False(editor.IsRateUsed);
        Assert.Equal(1m, editor.ExchangeRate);
        Assert.Equal("12,5", editor.TargetAmountText);   // the same amount arrives
        Assert.Null(editor.ExchangeRateHint);
        Assert.Equal("Amount (CHF)", editor.AmountLabel);
        Assert.Equal("Amount (CHF)", editor.TargetAmountLabel);
    }

    [Fact]
    public async Task BetweenTwoCurrencies_ThereAreTwoAmountsAndARate_AndTheAmountThatArrivesFollowsTheOneThatLeaves()
    {
        var editor = await new Setup().Ready(Savings, "100");
        editor.ExchangeRateText = "1,0625";

        Assert.True(editor.HasTwoAmounts);
        Assert.True(editor.IsRateUsed);
        Assert.Equal("106.25", editor.TargetAmountText);
        Assert.Equal("1 CHF = 1.0625 EUR", editor.ExchangeRateHint);
        Assert.Equal("Amount (CHF)", editor.AmountLabel);
        Assert.Equal("Amount (EUR)", editor.TargetAmountLabel);
        Assert.Null(editor.AccountAmountDisplay);   // that is for an income and an expense

        editor.AmountText = "200";
        Assert.Equal("212.50", editor.TargetAmountText);
    }

    [Fact]
    public async Task ChangingTheRate_WorksTheAmountThatArrivesOutAgain()
    {
        var editor = await new Setup().Ready(Savings, "100");

        editor.ExchangeRateText = "0.9";
        Assert.Equal("90.00", editor.TargetAmountText);

        editor.ExchangeRateText = "1.1";
        Assert.Equal("110.00", editor.TargetAmountText);
    }

    [Fact]
    public async Task ChangingTheAmountThatArrives_WorksTheAmountThatLeavesOut_AndTheRateStays()
    {
        var editor = await new Setup().Ready(Savings, "100");
        editor.ExchangeRateText = "0.94";

        editor.TargetAmountText = "47";

        Assert.Equal("50.00", editor.AmountText);
        Assert.Equal("0.94", editor.ExchangeRateText);
        Assert.Equal(0.94m, editor.ExchangeRate);
        Assert.Equal("47", editor.TargetAmountText);   // what was typed is not rewritten
    }

    [Fact]
    public async Task ATargetAmountThatIsNoAmount_EmptiesTheAmountThatLeaves()
    {
        var editor = await new Setup().Ready(Savings, "100");

        editor.TargetAmountText = "x";

        Assert.Equal(string.Empty, editor.AmountText);
        Assert.Equal("Enter a valid amount.", editor.TargetAmountError);
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    public async Task ABadRateOfATransfer_IsSaid_AndTheTransferCannotBeSaved(string text)
    {
        var editor = await new Setup().Ready(Savings, "100");

        editor.ExchangeRateText = text;

        Assert.Equal("Enter a valid exchange rate.", editor.ExchangeRateError);
        Assert.Equal(string.Empty, editor.TargetAmountText);
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task ChoosingATargetInTheCurrencyOfTheSource_TakesTheRateAway()
    {
        var editor = await new Setup().Ready(Savings, "100");
        editor.ExchangeRateText = "0.94";

        editor.TargetAccount = Wallet;

        Assert.False(editor.HasTwoAmounts);
        Assert.Equal(1m, editor.ExchangeRate);
        Assert.Equal("1.0000", editor.ExchangeRateText);
        Assert.Equal("100", editor.TargetAmountText);
        Assert.Null(editor.ExchangeRateError);

        // the rate that was typed is gone: going back to the other currency starts from 1 again
        editor.TargetAccount = Savings;
        Assert.Equal(1m, editor.ExchangeRate);
        Assert.Equal("100.00", editor.TargetAmountText);
    }

    // ── Saving ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ATransferBetweenTwoAccountsOfTheSameCurrency_IsSavedAsTwoLegs()
    {
        var setup  = new Setup();
        var editor = await setup.Ready(Wallet, "12,5");
        editor.Description = " to the wallet ";
        editor.Note        = "";
        editor.Date        = new DateTimeOffset(2026, 3, 15, 0, 0, 0, TimeSpan.Zero);
        editor.Time        = new TimeSpan(10, 30, 0);

        await editor.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(setup.Transactions.AddedTransfers);
        Assert.Empty(setup.Transactions.Added);
        Assert.Equal(1, setup.Saved);
        Assert.Equal(TransactionType.Transfer, debit.Type);
        Assert.Equal(TransactionType.Transfer, credit.Type);
        Assert.Equal(Main.Id, debit.AccountId);
        Assert.Equal(Wallet.Id, credit.AccountId);
        Assert.True(debit.IsDebit);
        Assert.False(credit.IsDebit);
        Assert.Equal(12.5m, debit.Amount);
        Assert.Equal(12.5m, debit.ConvertedAmount);
        Assert.Equal(12.5m, credit.Amount);
        Assert.Equal("CHF", debit.Currency.Code);
        Assert.Equal("CHF", credit.AccountCurrencyCode);
        Assert.Equal(1m, debit.ExchangeRate);
        Assert.Equal(1m, credit.ExchangeRate);
        Assert.Equal("to the wallet", debit.Description);
        Assert.Equal("to the wallet", credit.Description);
        Assert.Null(debit.Note);
        var moment = TransactionTime.Compose(new DateTime(2026, 3, 15), 10, 30, TimeZoneInfo.Local);
        Assert.Equal(moment, debit.TransactionDate);
        Assert.Equal(moment, credit.TransactionDate);
        Assert.NotEqual(debit.Id, credit.Id);
    }

    [Fact]
    public async Task ATransferBetweenTwoCurrencies_IsSavedWithEachLegInTheCurrencyOfItsAccount_AndBothWithTheRate()
    {
        var setup  = new Setup();
        var editor = await setup.Ready(Savings, "100");
        editor.ExchangeRateText = "1,0625";

        await editor.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(setup.Transactions.AddedTransfers);
        Assert.Equal(100m, debit.Amount);
        Assert.Equal("CHF", debit.Currency.Code);
        Assert.Equal(106.25m, credit.Amount);
        Assert.Equal(106.25m, credit.ConvertedAmount);
        Assert.Equal("EUR", credit.Currency.Code);
        Assert.Equal("Euro", credit.Currency.Name);
        Assert.Equal("EUR", credit.AccountCurrencyCode);
        Assert.Equal(1.0625m, debit.ExchangeRate);
        Assert.Equal(1.0625m, credit.ExchangeRate);
    }

    [Fact]
    public async Task ATransfer_HasNoCategoryCounterpartyOrTags_WhateverWasTypedThere()
    {
        var setup  = new Setup();
        var editor = await setup.Ready(Wallet);
        editor.CategoryField.Text     = "Fresh";
        editor.CounterpartyField.Text = "Shop";
        editor.TagsField.Input.Text   = "pending";

        await editor.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(setup.Transactions.AddedTransfers);
        foreach (var leg in new[] { debit, credit })
        {
            Assert.Null(leg.CategoryId);
            Assert.Null(leg.CounterpartyId);
            Assert.Empty(leg.TagIds);
        }
        Assert.Empty(setup.Categories.Added);
        Assert.Empty(setup.Counterparties.Added);
        Assert.Empty(setup.Tags.Added);
    }

    [Fact]
    public async Task WhenATransferIsRefusedByTheAgent_ItsMessageIsSaid()
    {
        var setup  = new Setup();
        var editor = await setup.Ready(Wallet);
        setup.Transactions.TransferError = new InvalidOperationException("Both accounts must differ.");

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Both accounts must differ.", editor.SaveError);
        Assert.Equal(0, setup.Saved);
        Assert.False(editor.IsSaving);
    }

    [Fact]
    public async Task WhenATransferCannotBeSaved_TheFormSaysSo_AndCanBeSavedAgain()
    {
        var setup  = new Setup();
        var editor = await setup.Ready(Wallet);
        setup.Transactions.TransferError = new IOException("the disk is full");   // a failure of the storage, not a refusal of the agent

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Failed to save the transfer. Please try again.", editor.SaveError);
        Assert.Equal(0, setup.Saved);
        Assert.True(editor.SaveCommand.CanExecute(null));

        setup.Transactions.TransferError = null;
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Null(editor.SaveError);
        Assert.Equal(1, setup.Saved);
        Assert.Single(setup.Transactions.AddedTransfers);
    }

    [Fact]
    public async Task WhileATransferIsSaved_ItCannotBeSavedAgain()
    {
        var setup  = new Setup();
        var editor = await setup.Ready(Wallet);
        setup.Transactions.SaveGate = new TaskCompletionSource();

        var running = editor.SaveCommand.ExecuteAsync(null);

        Assert.True(editor.IsSaving);
        Assert.False(editor.SaveCommand.CanExecute(null));

        setup.Transactions.SaveGate.SetResult();
        await running;
        Assert.Single(setup.Transactions.AddedTransfers);
    }

    // ── Editing ─────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATransfer_IsShownAsAWhole_WhicheverLegWasOpened(bool openedTheDebit)
    {
        var (debit, credit) = Transfer(Main, Savings, 100m, 106.25m, 1.0625m);
        var setup = new Setup();

        var editor = openedTheDebit
            ? await setup.Loaded(debit, credit)
            : await setup.Loaded(credit, debit, opened: Savings);

        Assert.True(editor.IsEditMode);
        Assert.True(editor.IsTransfer);
        Assert.Equal("Edit Transfer", editor.Title);
        Assert.Same(Main, editor.SourceAccount);
        Assert.Same(Savings, editor.TargetAccount);
        Assert.Equal("100.00", editor.AmountText);
        Assert.Equal("106.25", editor.TargetAmountText);
        Assert.Equal(1.0625m, editor.ExchangeRate);
        Assert.Equal("to savings", editor.Description);
        Assert.Equal("monthly", editor.Note);
        Assert.Equal("CHF", editor.CurrencyCode);
        Assert.True(editor.HasTwoAmounts);
    }

    [Fact]
    public async Task TheTypeOfAnEditedTransfer_CannotBeChanged_AndNoOtherTransactionCanBecomeOne()
    {
        var (debit, credit) = Transfer(Main, Wallet, 10m, 10m);
        var editor = await new Setup().Loaded(debit, credit);

        Assert.False(editor.SelectIncomeCommand.CanExecute(null));
        Assert.False(editor.SelectExpenseCommand.CanExecute(null));
        Assert.False(editor.SelectTransferCommand.CanExecute(null));

        var plain = await new Setup().Loaded(Leg(Main, true, 5m) with { Type = TransactionType.Expense });
        Assert.False(plain.SelectTransferCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnEditedTransfer_CannotBeSaved_UntilSomethingIsChanged()
    {
        var (debit, credit) = Transfer(Main, Wallet, 10m, 10m);
        var editor = await new Setup().Loaded(debit, credit);
        Assert.False(editor.SaveCommand.CanExecute(null));

        editor.AmountText = "11";
        Assert.True(editor.SaveCommand.CanExecute(null));

        editor.AmountText = "10.00";
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("target")]
    [InlineData("rate")]
    [InlineData("time")]
    [InlineData("note")]
    public async Task AnyChange_OfAnEditedTransfer_AllowsTheSave(string change)
    {
        var (debit, credit) = Transfer(Main, Savings, 100m, 106.25m, 1.0625m);
        var editor = await new Setup().Loaded(debit, credit);

        switch (change)
        {
            case "target": editor.TargetAmountText = "110"; break;
            case "rate":   editor.ExchangeRateText = "1.1"; break;
            case "time":   editor.Time = new TimeSpan(10, 31, 0); break;
            case "note":   editor.Note = "other"; break;
        }

        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task ChangingOnlyTheAmountThatArrives_AllowsTheSave_WhenTheAmountThatLeavesComesOutTheSame()
    {
        var (debit, credit) = Transfer(Main, Savings, 33.33m, 99.99m, 3m);
        var setup  = new Setup();
        var editor = await setup.Loaded(debit, credit);

        editor.TargetAmountText = "100";   // 100 / 3 = 33.33, as before

        Assert.Equal("33.33", editor.AmountText);
        Assert.True(editor.SaveCommand.CanExecute(null));

        await editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal(100m, Assert.Single(setup.Transactions.UpdatedTransfers).Credit.Amount);
    }

    [Fact]
    public async Task AnEditedTransfer_IsUpdatedWithBothLegs_AndKeepsTheirIdsAndWhatTheFormDoesNotShow()
    {
        var (debit, credit) = Transfer(Main, Savings, 100m, 106.25m, 1.0625m);
        var setup  = new Setup();
        var editor = await setup.Loaded(debit, credit);
        editor.AmountText = "200";

        await editor.SaveCommand.ExecuteAsync(null);

        var (newDebit, newCredit) = Assert.Single(setup.Transactions.UpdatedTransfers);
        Assert.Empty(setup.Transactions.AddedTransfers);
        Assert.Equal(debit.Id, newDebit.Id);
        Assert.Equal(credit.Id, newCredit.Id);
        Assert.Equal(200m, newDebit.Amount);
        Assert.Equal(212.5m, newCredit.Amount);
        Assert.Equal(1.0625m, newDebit.ExchangeRate);
        Assert.Equal(debit.CreatedAt, newDebit.CreatedAt);
        Assert.Equal("#7C6AF7", newDebit.Color);
        Assert.Equal(1, setup.Saved);
    }

    [Fact]
    public async Task ATransferOpenedFromTheCreditLeg_IsSavedWithTheDebitOnTheSourceAccount()
    {
        var (debit, credit) = Transfer(Main, Wallet, 10m, 10m);
        var setup  = new Setup();
        var editor = await setup.Loaded(credit, debit, opened: Wallet);
        editor.AmountText = "12";

        await editor.SaveCommand.ExecuteAsync(null);

        var (newDebit, newCredit) = Assert.Single(setup.Transactions.UpdatedTransfers);
        Assert.Equal(Main.Id, newDebit.AccountId);
        Assert.True(newDebit.IsDebit);
        Assert.Equal(Wallet.Id, newCredit.AccountId);
        Assert.False(newCredit.IsDebit);
    }

    [Fact]
    public async Task AnOlderTransfer_HasItsRateWorkedOutFromTheAmounts()
    {
        var (debit, credit) = Transfer(Main, Savings, 100m, 106.25m);
        debit = debit with { Currency = new Currency { Code = "EUR" }, ExchangeRate = 1m };   // older: money in the target currency on the source leg

        var editor = await new Setup().Loaded(debit, credit);

        Assert.Equal(1.0625m, editor.ExchangeRate);
        Assert.Equal("106.25", editor.TargetAmountText);
    }

    [Fact]
    public async Task AnArchivedAccountOfAnEditedTransfer_IsOnTheLists_TheOthersAreNot()
    {
        var (debit, credit) = Transfer(Main, Old, 10m, 10m);

        var editor = await new Setup().Loaded(debit, credit);

        Assert.Same(Old, editor.TargetAccount);
        Assert.Contains(Old, editor.AvailableAccounts);
        Assert.Contains(Old, editor.TargetAccounts);      // the chosen target is on its list
        Assert.DoesNotContain(Main, editor.TargetAccounts);   // the source is not
    }

    [Fact]
    public void ATransferCanBeEditedWhenItHasItsOtherLeg()
    {
        var (debit, _) = Transfer(Main, Wallet, 1m, 1m);

        Assert.True(TransactionEditorViewModel.CanEdit(debit));
        Assert.False(TransactionEditorViewModel.CanEdit(debit with { LinkedTransactionId = null }));
    }

    [Fact]
    public void ATransferIsNotEditedWithoutItsOtherLeg_OrWithALegOfTheSameDirection()
    {
        var (debit, credit) = Transfer(Main, Wallet, 1m, 1m);
        var setup = new Setup();

        Assert.Throws<ArgumentException>(() => setup.Editor(debit));
        Assert.Throws<ArgumentException>(() => setup.Editor(debit, debit with { Id = Guid.NewGuid() }));
        setup.Editor(debit, credit);   // this one is fine
    }

    // ── Deleting ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task DeletingATransfer_AsksWhetherToDeleteBothLegs_AndNamesTheAccountOfTheOtherOne()
    {
        var (debit, credit) = Transfer(Main, Savings, 100m, 106.25m, 1.0625m);
        var editor = await new Setup().Loaded(debit, credit);

        editor.DeleteCommand.Execute(null);

        Assert.Equal("Delete Transfer", editor.DeleteDialog!.Title);
        Assert.Contains("The other leg on Savings will be deleted too.", editor.DeleteDialog.Message);
    }

    [Fact]
    public async Task DeletingATransferFromItsCreditLeg_NamesTheDebitAccount()
    {
        var (debit, credit) = Transfer(Main, Savings, 100m, 106.25m, 1.0625m);
        var editor = await new Setup().Loaded(credit, debit, opened: Savings);

        editor.DeleteCommand.Execute(null);

        Assert.Contains("The other leg on Main will be deleted too.", editor.DeleteDialog!.Message);
    }

    [Fact]
    public async Task ConfirmingTheDeletionOfATransfer_DeletesItAndBothLegsGo()
    {
        var (debit, credit) = Transfer(Main, Wallet, 10m, 10m);
        var setup = new Setup();
        setup.Transactions.Transactions.AddRange([debit, credit]);
        var editor = await setup.Loaded(debit, credit);
        editor.DeleteCommand.Execute(null);

        await editor.DeleteDialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(debit.Id, Assert.Single(setup.Transactions.Deleted).Id);
        Assert.Empty(setup.Transactions.Transactions);
        Assert.Equal(1, setup.Deleted);
    }

    [Fact]
    public async Task AnAmountInAnotherCurrencyIsStillAPlainTransaction_WithNoAccountsInPlay()
    {
        var setup  = new Setup();
        var editor = await setup.Loaded();
        editor.AmountText = "10";
        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");
        editor.ExchangeRateText = "0.9";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Empty(setup.Transactions.AddedTransfers);
        Assert.Equal(9m, Assert.Single(setup.Transactions.Added).ConvertedAmount);
    }

    // ── What the view is told ───────────────────────────────────────────────────────────
    // The view shows and hides fields by these properties, so each change must say which of them changed (the values alone are not enough).

    private static List<string> Changes(TransactionEditorViewModel editor)
    {
        var names = new List<string>();
        editor.PropertyChanged += (_, e) => names.Add(e.PropertyName!);
        return names;
    }

    [Fact]
    public async Task ChoosingAnotherCurrency_TellsTheViewThatTheRateIsNowAsked()
    {
        var editor  = await new Setup().Loaded();
        var changes = Changes(editor);

        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");

        foreach (var name in new[]
                 {
                     nameof(TransactionEditorViewModel.IsForeign), nameof(TransactionEditorViewModel.IsRateUsed), nameof(TransactionEditorViewModel.ExchangeRate),
                     nameof(TransactionEditorViewModel.ExchangeRateError), nameof(TransactionEditorViewModel.ExchangeRateHint),
                     nameof(TransactionEditorViewModel.AccountAmountDisplay), nameof(TransactionEditorViewModel.CurrencyCode),
                 })
            Assert.Contains(name, changes);
    }

    [Fact]
    public async Task ChoosingTheTypeTransfer_TellsTheViewWhatChangesWithIt()
    {
        var editor  = await new Setup().Loaded();
        var changes = Changes(editor);

        editor.SelectTransferCommand.Execute(null);

        foreach (var name in new[]
                 {
                     nameof(TransactionEditorViewModel.IsTransfer), nameof(TransactionEditorViewModel.IsForeign), nameof(TransactionEditorViewModel.IsRateUsed),
                     nameof(TransactionEditorViewModel.HasTwoAmounts), nameof(TransactionEditorViewModel.AmountLabel),
                 })
            Assert.Contains(name, changes);
    }

    [Theory]
    [InlineData("source")]
    [InlineData("target")]
    public async Task ChoosingAnAccountOfATransfer_TellsTheViewAboutTheTwoAmountsAndTheRate(string which)
    {
        var editor = await new Setup().Loaded();
        editor.SelectTransferCommand.Execute(null);
        var changes = Changes(editor);

        if (which == "source")
            editor.SourceAccount = Savings;
        else
            editor.TargetAccount = Savings;

        foreach (var name in new[]
                 {
                     nameof(TransactionEditorViewModel.HasTwoAmounts), nameof(TransactionEditorViewModel.IsRateUsed),
                     nameof(TransactionEditorViewModel.ExchangeRateHint), nameof(TransactionEditorViewModel.ExchangeRateError),
                 })
            Assert.Contains(name, changes);
    }

    [Fact]
    public async Task TypingTheRateOrTheAmount_TellsTheViewAboutTheRateAndTheConvertedAmount()
    {
        var editor = await new Setup().Loaded();
        editor.SelectedCurrency = editor.AvailableCurrencies.Single(c => c.Code == "EUR");
        var changes = Changes(editor);

        editor.ExchangeRateText = "0.9";
        Assert.Contains(nameof(TransactionEditorViewModel.ExchangeRate), changes);
        Assert.Contains(nameof(TransactionEditorViewModel.ExchangeRateError), changes);
        Assert.Contains(nameof(TransactionEditorViewModel.ExchangeRateHint), changes);
        Assert.Contains(nameof(TransactionEditorViewModel.AccountAmountDisplay), changes);

        changes.Clear();
        editor.AmountText = "10";
        Assert.Contains(nameof(TransactionEditorViewModel.AccountAmountDisplay), changes);
        Assert.Contains(nameof(TransactionEditorViewModel.AmountError), changes);
    }
}
