using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountListDeleteTests
{
    private static Account AnAccount(string name, bool hidden = false, bool archived = false) => new()
    {
        Id         = Guid.NewGuid(),
        Name       = name,
        Currency   = new Currency { Code = "PLN" },
        IsHidden   = hidden,
        IsArchived = archived,
    };

    private static async Task<(AccountListViewModel List, FakeAccountAgent Agent)> LoadedAsync(params Account[] accounts)
    {
        var agent = new FakeAccountAgent { Accounts = [.. accounts] };
        var list  = Lists.Create(agent, () => Task.CompletedTask);
        await list.LoadCommand.ExecuteAsync(null);
        return (list, agent);
    }

    private static Task ChooseDeleteAsync(AccountListViewModel list, int index = 0)
    {
        list.OpenActionsCommand.Execute(list.Accounts[index]);
        return list.Actions.Single(a => a.Label == "Delete account").Command.ExecuteAsync(null);
    }

    [Fact]
    public async Task ChoosingDelete_ClosesTheSheet_AndAsksWhatWouldBeDeleted()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Wallet"));
        agent.DeletionInfo = new AccountDeletionInfo(3, [new AccountLegCount(Guid.NewGuid(), "Savings", 1)]);

        await ChooseDeleteAsync(list);

        Assert.False(list.IsActionsOpen);
        Assert.True(list.IsDeleteDialogOpen);
        var dialog = list.DeleteDialog!;
        Assert.Equal("Delete the account \"Wallet\" and its 3 transactions? This cannot be undone.", dialog.Message);
        Assert.True(dialog.HasTransfersMessage);
        Assert.True(dialog.IsReady);
        Assert.Empty(agent.Deleted);   // nothing is deleted before it is confirmed
    }

    [Fact]
    public async Task Confirming_DeletesTheAccount_ClosesTheQuestion_AndTheListNoLongerHasIt()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Wallet"), AnAccount("Savings"));
        await ChooseDeleteAsync(list, 0);

        await list.DeleteDialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("Wallet", Assert.Single(agent.Deleted).Name);
        Assert.False(list.IsDeleteDialogOpen);
        Assert.Equal(["Savings"], list.Accounts.Select(a => a.Name).ToArray());
        Assert.Null(list.Banner);
    }

    [Fact]
    public async Task DeletingTheLastAccount_LeavesTheListEmpty()
    {
        var (list, _) = await LoadedAsync(AnAccount("Wallet"));
        await ChooseDeleteAsync(list);

        await list.DeleteDialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.True(list.IsEmpty);
    }

    [Fact]
    public async Task Cancelling_DeletesNothing_AndClosesTheQuestion()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Wallet"));
        await ChooseDeleteAsync(list);

        list.DeleteDialog!.CancelCommand.Execute(null);

        Assert.False(list.IsDeleteDialogOpen);
        Assert.Empty(agent.Deleted);
        Assert.Single(list.Accounts);
    }

    [Fact]
    public async Task WhenTheAccountCannotBeDeleted_TheQuestionStaysOpenWithTheError_AndTheListIsAsItWas()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Wallet"));
        agent.FailsToDelete = true;
        await ChooseDeleteAsync(list);

        await list.DeleteDialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.True(list.IsDeleteDialogOpen);
        Assert.Equal("Failed to delete account. Please try again.", list.DeleteDialog!.Error);
        Assert.Single(list.Accounts);
    }

    [Fact]
    public async Task WhenWhatWouldBeDeletedCannotBeRead_TheQuestionSaysSo_AndCannotBeConfirmed()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Wallet"));
        agent.FailsToDescribe = true;

        await ChooseDeleteAsync(list);

        Assert.True(list.IsDeleteDialogOpen);
        Assert.Equal("Failed to read the account. Please try again.", list.DeleteDialog!.Error);
        Assert.False(list.DeleteDialog.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task Back_ClosesTheQuestionFirst_ThenNothingIsLeftToClose()
    {
        var (list, _) = await LoadedAsync(AnAccount("Wallet"));
        await ChooseDeleteAsync(list);

        Assert.True(list.TryGoBack());
        Assert.False(list.IsDeleteDialogOpen);
        Assert.False(list.TryGoBack());
    }

    [Fact]
    public async Task AHiddenAccount_CanBeDeleted_AndAnArchivedOneCannotBeUntilItIsTakenOutOfTheArchive()
    {
        var (list, _) = await LoadedAsync(AnAccount("Secret", hidden: true), AnAccount("Old", archived: true));

        list.OpenActionsCommand.Execute(list.Accounts[0]);
        Assert.Contains("Delete account", list.Actions.Select(a => a.Label));

        list.OpenActionsCommand.Execute(list.Accounts[1]);
        Assert.DoesNotContain("Delete account", list.Actions.Select(a => a.Label));
    }

    [Fact]
    public async Task TheDeletionIsDestructive_InTheSheet_AndAnotherQuestionReplacesThePreviousOne()
    {
        var (list, _) = await LoadedAsync(AnAccount("Wallet"), AnAccount("Savings"));
        await ChooseDeleteAsync(list, 0);
        var first = list.DeleteDialog;

        await ChooseDeleteAsync(list, 1);

        Assert.NotSame(first, list.DeleteDialog);
        Assert.Contains("Savings", list.DeleteDialog!.Message);
    }
}
