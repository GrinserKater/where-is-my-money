using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountScreenLauncherTests
{
    internal sealed class FirstScreen : ViewModelBase
    {
    }

    private static readonly Account Main = new() { Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "CHF" } };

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

        public Wired()
        {
            Shell    = new ShellViewModel(First);
            Launcher = new AccountScreenLauncher(
                Shell, Transactions, new NamesOfCategories(), new NamesOfCounterparties(), new FakeTagAgent(), new FakeCurrencyAgent(), () => [], _ => null,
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
}
