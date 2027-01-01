using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountScreenLauncherTests
{
    internal sealed class FirstScreen : ViewModelBase
    {
    }

    private static readonly Account Main = new() { Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "CHF" } };
    private static readonly Account Savings = new() { Id = Guid.NewGuid(), Name = "Savings", Currency = new Currency { Code = "EUR" } };

    [Fact]
    public async Task Open_ShowsTheScreenOfTheAccountOverTheList_AndReadsItsFirstPage()
    {
        var first        = new FirstScreen();
        var shell        = new ShellViewModel(first);
        var transactions = new PagedTransactionAgent();
        transactions.Transactions.Add(new Transaction { Id = Guid.NewGuid(), AccountId = Main.Id, Description = "lunch", Type = TransactionType.Expense, IsDebit = true });
        var launcher = new AccountScreenLauncher(shell, transactions, new NamesOfCategories(), new NamesOfCounterparties(), new FakeTagAgent(), new FakeCurrencyAgent(), () => [], _ => null, () => Task.CompletedTask);

        await launcher.Open(new AccountListItem(Main, 10m));

        var screen = Assert.IsType<AccountScreenViewModel>(shell.Current);
        Assert.Equal("Main", screen.Name);
        Assert.Single(screen.Items);
        Assert.Equal(2, shell.Depth);
    }

    [Fact]
    public async Task Back_FromTheScreen_ReturnsToTheList()
    {
        var first    = new FirstScreen();
        var shell    = new ShellViewModel(first);
        var launcher = new AccountScreenLauncher(shell, new PagedTransactionAgent(), new NamesOfCategories(), new NamesOfCounterparties(), new FakeTagAgent(), new FakeCurrencyAgent(), () => [], _ => null, () => Task.CompletedTask);
        await launcher.Open(new AccountListItem(Main));

        Assert.True(shell.GoBack());

        Assert.Same(first, shell.Current);
    }

    [Fact]
    public async Task ATapOnARowOfTheList_OpensItsAccount_AndDoesNothingWithoutAnApp()
    {
        var agent = new FakeAccountAgent { Accounts = [Main] };
        var list  = Lists.Create(agent, () => Task.CompletedTask);
        await list.LoadCommand.ExecuteAsync(null);

        list.OpenCommand.Execute(list.Accounts[0]);   // nobody listens yet: nothing happens

        var opened = new List<AccountListItem>();
        list.OpenAccount = opened.Add;
        list.OpenCommand.Execute(list.Accounts[0]);

        Assert.Equal([list.Accounts[0]], opened);
    }

    [Fact]
    public async Task TheArrowOfTheScreen_ReturnsToTheList_AndAScreenThatWasLeftCannotTakeAnotherOneOff()
    {
        var first    = new FirstScreen();
        var shell    = new ShellViewModel(first);
        var launcher = new AccountScreenLauncher(shell, new PagedTransactionAgent(), new NamesOfCategories(), new NamesOfCounterparties(), new FakeTagAgent(), new FakeCurrencyAgent(), () => [], _ => null, () => Task.CompletedTask);
        await launcher.Open(new AccountListItem(Main));
        var screen = (AccountScreenViewModel)shell.Current;

        screen.BackCommand.Execute(null);
        Assert.Same(first, shell.Current);

        screen.BackCommand.Execute(null);   // it was already left
        Assert.Same(first, shell.Current);
        Assert.Equal(1, shell.Depth);
    }

    [Fact]
    public async Task TheArrowOfAScreenThatIsNotOnTop_DoesNotTakeAnotherScreenOff()
    {
        var first    = new FirstScreen();
        var shell    = new ShellViewModel(first);
        var launcher = new AccountScreenLauncher(shell, new PagedTransactionAgent(), new NamesOfCategories(), new NamesOfCounterparties(), new FakeTagAgent(), new FakeCurrencyAgent(), () => [], _ => null, () => Task.CompletedTask);
        await launcher.Open(new AccountListItem(Main));
        var screen = (AccountScreenViewModel)shell.Current;
        var above  = new FirstScreen();
        shell.Push(above);

        screen.BackCommand.Execute(null);

        Assert.Same(above, shell.Current);
        Assert.Equal(3, shell.Depth);
    }

    private sealed class Wired
    {
        public FirstScreen           First        { get; } = new();
        public ShellViewModel        Shell        { get; }
        public PagedTransactionAgent Transactions { get; } = new();
        public AccountScreenLauncher Launcher     { get; }
        public int Changes { get; private set; }

        /// <summary>The accounts of the app, for a transfer.</summary>
        public List<AccountListItem> Accounts { get; } = [new AccountListItem(Main), new AccountListItem(Savings)];

        public Wired()
        {
            Shell    = new ShellViewModel(First);
            Launcher = new AccountScreenLauncher(
                Shell, Transactions, new NamesOfCategories(), new NamesOfCounterparties(), new FakeTagAgent(), new FakeCurrencyAgent(), () => Accounts, _ => null,
                () =>
                {
                    Changes++;
                    return Task.CompletedTask;
                });
        }

        public async Task<AccountScreenViewModel> OpenScreen(Account? account = null)
        {
            await Launcher.Open(new AccountListItem(account ?? Main, 0m));
            return (AccountScreenViewModel)Shell.Current;
        }

        public async Task<TransactionEditorViewModel> OpenForm(AccountScreenViewModel screen)
        {
            await screen.AddCommand.ExecuteAsync(null);
            return Assert.IsType<TransactionEditorViewModel>(Shell.Current);
        }
    }

    [Fact]
    public async Task ThePlusOfTheScreen_ShowsTheFormOverIt()
    {
        var wired  = new Wired();
        var screen = await wired.OpenScreen();

        var editor = await wired.OpenForm(screen);

        Assert.True(editor.IsLoaded);
        Assert.Equal(3, wired.Shell.Depth);
    }

    [Fact]
    public async Task ASavedTransaction_ShowsOnTheScreen_AndTheListIsToldWhenTheScreenIsLeft()
    {
        var wired  = new Wired();
        var screen = await wired.OpenScreen();
        var editor = await wired.OpenForm(screen);
        editor.AmountText   = "7,5";
        editor.Description  = "coffee";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Same(screen, wired.Shell.Current);
        Assert.Equal("coffee", Assert.Single(screen.Items).Transaction.Description);
        Assert.Equal(0, wired.Changes);   // the list is not on show yet

        screen.BackCommand.Execute(null);

        Assert.Same(wired.First, wired.Shell.Current);
        Assert.Equal(1, wired.Changes);
    }

    [Fact]
    public async Task ACanceledForm_ChangesNothing_AndLeavingTheScreenDoesNotTouchTheList()
    {
        var wired  = new Wired();
        var screen = await wired.OpenScreen();
        var editor = await wired.OpenForm(screen);

        editor.CancelCommand.Execute(null);
        screen.BackCommand.Execute(null);

        Assert.Equal(0, wired.Changes);
        Assert.Empty(screen.Items);
    }

    [Fact]
    public async Task LeavingAScreenThatWasNotChanged_DoesNotTouchTheList()
    {
        var wired  = new Wired();
        var screen = await wired.OpenScreen();

        screen.BackCommand.Execute(null);

        Assert.Equal(0, wired.Changes);
    }

    [Fact]
    public async Task ATapOnARow_ShowsItsForm_AndADeletedTransactionLeavesTheScreen()
    {
        var wired = new Wired();
        wired.Transactions.Transactions.Add(new Transaction
        {
            Id = Guid.NewGuid(), AccountId = Main.Id, Type = TransactionType.Expense, IsDebit = true, Amount = 4m, ConvertedAmount = 4m,
            Currency = new Currency { Code = "CHF" }, AccountCurrencyCode = "CHF", Description = "bun",
        });
        var screen = await wired.OpenScreen();

        await screen.OpenCommand.ExecuteAsync(screen.Items[0]);
        var editor = Assert.IsType<TransactionEditorViewModel>(wired.Shell.Current);
        Assert.True(editor.IsEditMode);
        editor.DeleteCommand.Execute(null);
        await editor.DeleteDialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.Same(screen, wired.Shell.Current);
        Assert.True(screen.IsEmpty);
    }

    [Fact]
    public async Task OnAnArchivedAccount_TheFormCannotBeOpened()
    {
        var wired  = new Wired();
        var screen = await wired.OpenScreen(Main with { IsArchived = true });

        Assert.False(screen.AddCommand.CanExecute(null));
    }

    // ── Transfers, from the screen to the form and back ─────────────────────────────────

    private static (Transaction Debit, Transaction Credit) TransferOf(decimal sent, decimal received, decimal rate)
    {
        var debit = new Transaction
        {
            Id = Guid.NewGuid(), AccountId = Main.Id, Type = TransactionType.Transfer, IsDebit = true, Amount = sent, ConvertedAmount = sent,
            Currency = new Currency { Code = "CHF" }, AccountCurrencyCode = "CHF", ExchangeRate = rate, Description = "to savings",
            TransactionDate = new DateTimeOffset(2026, 3, 15, 10, 0, 0, TimeSpan.Zero),
        };
        var credit = debit with
        {
            Id = Guid.NewGuid(), AccountId = Savings.Id, IsDebit = false, Amount = received, ConvertedAmount = received,
            Currency = new Currency { Code = "EUR" }, AccountCurrencyCode = "EUR",
        };
        return (debit with { LinkedTransactionId = credit.Id }, credit with { LinkedTransactionId = debit.Id });
    }

    [Fact]
    public async Task ATapOnATransfer_ShowsItsFormWithBothLegs()
    {
        var wired = new Wired();
        var (debit, credit) = TransferOf(100m, 106.25m, 1.0625m);
        wired.Transactions.Transactions.AddRange([debit, credit]);
        var screen = await wired.OpenScreen(Main);

        await screen.OpenCommand.ExecuteAsync(screen.Items[0]);

        var editor = Assert.IsType<TransactionEditorViewModel>(wired.Shell.Current);
        Assert.True(editor.IsTransfer);
        Assert.Equal("Edit Transfer", editor.Title);
        Assert.Equal("Main", editor.SourceAccount!.Name);
        Assert.Equal("Savings", editor.TargetAccount!.Name);
        Assert.Equal("106.25", editor.TargetAmountText);
    }

    [Fact]
    public async Task AnEditedTransfer_ChangesTheBalanceOfTheScreen_AndTheListIsToldWhenTheScreenIsLeft()
    {
        var wired = new Wired();
        var main  = Main with { InitialBalance = 500m };
        var (debit, credit) = TransferOf(100m, 106.25m, 1.0625m);
        wired.Transactions.Transactions.AddRange([debit with { AccountId = main.Id }, credit]);
        var screen = await wired.OpenScreen(main);
        await screen.OpenCommand.ExecuteAsync(screen.Items[0]);
        var editor = (TransactionEditorViewModel)wired.Shell.Current;
        editor.AmountText = "150";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Same(screen, wired.Shell.Current);
        Assert.Equal($"-{150m.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)} CHF", screen.Items[0].AmountDisplay);
        Assert.Equal($"{350m.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)} CHF", screen.BalanceDisplay);   // 500 - 150
        Assert.Equal(159.38m, Assert.Single(wired.Transactions.UpdatedTransfers).Credit.Amount);   // 150 x 1.0625, rounded
        Assert.Equal(0, wired.Changes);

        screen.BackCommand.Execute(null);
        Assert.Equal(1, wired.Changes);
    }

    [Fact]
    public async Task ANewTransferFromThePlus_ShowsOnTheScreenOfItsSourceAccount_WithTheNewBalance()
    {
        var wired  = new Wired();
        var main   = Main with { InitialBalance = 100m };
        var screen = await wired.OpenScreen(main);
        var editor = await wired.OpenForm(screen);
        editor.SelectTransferCommand.Execute(null);
        editor.SourceAccount = editor.AvailableAccounts.Single(a => a.Name == "Main");
        editor.TargetAccount = editor.TargetAccounts.Single(a => a.Name == "Savings");
        editor.AmountText = "10";
        editor.ExchangeRateText = "1.05";

        await editor.SaveCommand.ExecuteAsync(null);

        var (debit, credit) = Assert.Single(wired.Transactions.AddedTransfers);
        Assert.Equal(10.5m, credit.Amount);
        Assert.Equal(Main.Id, debit.AccountId);
        Assert.Same(screen, wired.Shell.Current);
        var row = Assert.Single(screen.Items);
        Assert.Equal(TransactionType.Transfer, row.Transaction.Type);
        Assert.Equal($"{90m.ToString("N2", System.Globalization.CultureInfo.CurrentCulture)} CHF", screen.BalanceDisplay);
    }

    [Fact]
    public async Task ADeletedTransfer_GoesWithBothLegs_AndLeavesTheScreenEmpty()
    {
        var wired = new Wired();
        var (debit, credit) = TransferOf(100m, 106.25m, 1.0625m);
        wired.Transactions.Transactions.AddRange([debit, credit]);
        var screen = await wired.OpenScreen(Main);
        await screen.OpenCommand.ExecuteAsync(screen.Items[0]);
        var editor = (TransactionEditorViewModel)wired.Shell.Current;
        editor.DeleteCommand.Execute(null);
        Assert.Contains("The other leg on Savings will be deleted too.", editor.DeleteDialog!.Message);

        await editor.DeleteDialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Same(screen, wired.Shell.Current);
        Assert.True(screen.IsEmpty);
        Assert.Empty(wired.Transactions.Transactions);
    }

    [Fact]
    public async Task ATransferWhoseOtherLegCannotBeRead_ShowsNoForm_AndTheScreenSaysSo()
    {
        var wired = new Wired();
        var (debit, credit) = TransferOf(100m, 106.25m, 1.0625m);
        wired.Transactions.Transactions.AddRange([debit, credit]);
        var screen = await wired.OpenScreen(Main);
        wired.Transactions.FailsToFindById = true;

        await screen.OpenCommand.ExecuteAsync(screen.Items[0]);

        Assert.Same(screen, wired.Shell.Current);
        Assert.Equal("Failed to open the transfer. Please try again.", screen.OpenError);
    }
}
