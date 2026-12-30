using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class DeleteAccountViewModelTests
{
    private static readonly Account Main = new() { Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "PLN" } };

    private static (DeleteAccountViewModel Vm, FakeAccountAgent Agent, int[] Calls) Create(AccountDeletionInfo? info = null)
    {
        var agent = new FakeAccountAgent { Accounts = [Main], DeletionInfo = info ?? new AccountDeletionInfo(0, []) };
        var calls = new int[2];   // deleted, cancelled
        var vm    = new DeleteAccountViewModel(agent, Main, () => calls[0]++, () => calls[1]++);
        return (vm, agent, calls);
    }

    [Fact]
    public async Task AnAccountWithoutTransactions_SaysSo()
    {
        var (vm, _, _) = Create();

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Delete Account", vm.Title);
        Assert.Equal("Delete the account \"Main\"? It has no transactions. This cannot be undone.", vm.Message);
        Assert.False(vm.HasTransfersMessage);
        Assert.True(vm.IsReady);
    }

    [Theory]
    [InlineData(1, "1 transaction")]
    [InlineData(5, "5 transactions")]
    public async Task TheQuestion_SaysHowManyTransactionsAreDeleted(int count, string counted)
    {
        var (vm, _, _) = Create(new AccountDeletionInfo(count, []));

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal($"Delete the account \"Main\" and its {counted}? This cannot be undone.", vm.Message);
        Assert.False(vm.HasTransfersMessage);
    }

    [Fact]
    public async Task OneTransferToOneAccount_IsDescribed()
    {
        var (vm, _, _) = Create(new AccountDeletionInfo(3, [new AccountLegCount(Guid.NewGuid(), "Savings", 1)]));

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal("1 of them is a transfer: its other leg in the account Savings (1) is deleted too, and the balance of that account changes.", vm.TransfersMessage);
        Assert.True(vm.HasTransfersMessage);
    }

    [Fact]
    public async Task TransfersToSeveralAccounts_AreDescribed()
    {
        var (vm, _, _) = Create(new AccountDeletionInfo(9, [
            new AccountLegCount(Guid.NewGuid(), "Savings", 2),
            new AccountLegCount(Guid.NewGuid(), "Rent", 1),
            new AccountLegCount(Guid.NewGuid(), "Cash", 4)]));

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal("7 of them are transfers: their other legs in the accounts Savings (2), Rent (1) and Cash (4) are deleted too, and the balances of those accounts change.", vm.TransfersMessage);
    }

    [Fact]
    public async Task TwoAccounts_AreJoinedWithAnd()
    {
        var (vm, _, _) = Create(new AccountDeletionInfo(3, [new AccountLegCount(Guid.NewGuid(), "A", 1), new AccountLegCount(Guid.NewGuid(), "B", 2)]));

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal("3 of them are transfers: their other legs in the accounts A (1) and B (2) are deleted too, and the balances of those accounts change.", vm.TransfersMessage);
    }

    [Fact]
    public void BeforeTheAgentHasSaidWhatWouldBeDeleted_ItCannotBeConfirmed()
    {
        var (vm, agent, _) = Create();

        Assert.False(vm.ConfirmCommand.CanExecute(null));
        Assert.Equal(string.Empty, vm.Message);
        Assert.Empty(agent.Deleted);
    }

    [Fact]
    public async Task WhenWhatWouldBeDeletedCannotBeRead_ItSaysSo_AndCannotBeConfirmed()
    {
        var (vm, agent, _) = Create();
        agent.FailsToDescribe = true;

        await vm.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Failed to read the account. Please try again.", vm.Error);
        Assert.True(vm.HasError);
        Assert.False(vm.IsReady);
        Assert.False(vm.ConfirmCommand.CanExecute(null));

        agent.FailsToDescribe = false;
        await vm.LoadCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task Confirm_DeletesTheAccount_AndTellsThatItIsDone()
    {
        var (vm, agent, calls) = Create(new AccountDeletionInfo(2, []));
        await vm.LoadCommand.ExecuteAsync(null);

        await vm.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(Main, Assert.Single(agent.Deleted));
        Assert.Equal(1, calls[0]);
        Assert.Equal(0, calls[1]);
        Assert.False(vm.IsDeleting);
    }

    [Fact]
    public async Task WhenTheAccountCannotBeDeleted_TheErrorIsSaid_AndTheQuestionStaysOpen()
    {
        var (vm, agent, calls) = Create();
        agent.FailsToDelete = true;
        await vm.LoadCommand.ExecuteAsync(null);

        await vm.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("Failed to delete account. Please try again.", vm.Error);
        Assert.Equal(0, calls[0]);
        Assert.False(vm.IsDeleting);
        Assert.True(vm.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task Cancel_DeletesNothing()
    {
        var (vm, agent, calls) = Create();
        await vm.LoadCommand.ExecuteAsync(null);

        vm.CancelCommand.Execute(null);

        Assert.Equal(1, calls[1]);
        Assert.Equal(0, calls[0]);
        Assert.Empty(agent.Deleted);
    }
}
