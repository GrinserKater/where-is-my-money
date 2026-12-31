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
        var launcher = new AccountScreenLauncher(shell, transactions, new NamesOfCategories(), new NamesOfCounterparties(), _ => null);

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
        var launcher = new AccountScreenLauncher(shell, new PagedTransactionAgent(), new NamesOfCategories(), new NamesOfCounterparties(), _ => null);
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
}
