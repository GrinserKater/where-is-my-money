using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountListArchiveTests
{
    private static Account AnAccount(string name, bool archived = false, AccountGroup? group = null) => new()
    {
        Id         = Guid.NewGuid(),
        Name       = name,
        Currency   = new Currency { Code = "PLN" },
        IsArchived = archived,
        Group      = group,
        Icon       = "card",
        Color      = "#7C6AF7",
        IsHidden   = true,
    };

    private static async Task<(AccountListViewModel List, FakeAccountAgent Agent)> LoadedAsync(params Account[] accounts)
    {
        var agent = new FakeAccountAgent { Accounts = [.. accounts] };
        var list  = Lists.Create(agent, () => Task.CompletedTask);
        await list.LoadCommand.ExecuteAsync(null);
        return (list, agent);
    }

    [Fact]
    public async Task AnItemOfTheList_SaysWhatTheListShowsOfTheAccount()
    {
        var group = new AccountGroup { Id = Guid.NewGuid(), Name = "Cash" };
        var account = AnAccount("Main", archived: true, group);

        var (list, _) = await LoadedAsync(account);

        var item = Assert.Single(list.Accounts);
        Assert.Equal(account.Id, item.Id);
        Assert.Equal("Main", item.Name);
        Assert.Equal("PLN", item.CurrencyCode);
        Assert.Equal("Cash", item.GroupName);
        Assert.Equal("card", item.Icon);
        Assert.Equal("#7C6AF7", item.Color);
        Assert.True(item.IsHidden);
        Assert.True(item.IsArchived);
        Assert.Same(account, item.Account);
    }

    [Fact]
    public async Task AnAccountWithoutAGroup_HasNoGroupName()
    {
        var (list, _) = await LoadedAsync(AnAccount("Main"));

        Assert.Null(list.Accounts[0].GroupName);
    }

    [Fact]
    public async Task Archive_ArchivesTheAccount_AndTheListShowsItArchived()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Main"), AnAccount("Savings"));

        await list.ArchiveCommand.ExecuteAsync(list.Accounts[1]);

        Assert.True(Assert.Single(agent.Updated).IsArchived);
        Assert.Equal("Savings", agent.Updated[0].Name);
        Assert.False(list.Accounts[0].IsArchived);
        Assert.True(list.Accounts[1].IsArchived);
        Assert.False(list.HasError);
        Assert.Equal(2, list.Accounts.Count);
    }

    [Fact]
    public async Task Unarchive_TakesTheAccountOutOfTheArchive()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Main", archived: true));

        await list.UnarchiveCommand.ExecuteAsync(list.Accounts[0]);

        Assert.False(Assert.Single(agent.Updated).IsArchived);
        Assert.False(list.Accounts[0].IsArchived);
    }

    [Fact]
    public async Task Archiving_KeepsWhatTheListDoesNotChange()
    {
        var group = new AccountGroup { Id = Guid.NewGuid(), Name = "Cash" };
        var (list, agent) = await LoadedAsync(AnAccount("Main", group: group));

        await list.ArchiveCommand.ExecuteAsync(list.Accounts[0]);

        var saved = Assert.Single(agent.Updated);
        Assert.Equal("Cash", saved.Group!.Name);
        Assert.Equal("card", saved.Icon);
        Assert.True(saved.IsHidden);
    }

    [Fact]
    public async Task WhenTheAccountCannotBeArchived_TheErrorIsSaid_AndTheListStaysAsItWas()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Main"));
        agent.FailsToUpdate = true;

        await list.ArchiveCommand.ExecuteAsync(list.Accounts[0]);

        Assert.Equal("Failed to archive account. Please try again.", list.Banner);
        Assert.True(list.HasBanner);
        Assert.False(list.HasError);
        Assert.False(list.Accounts[0].IsArchived);
        Assert.Single(list.Accounts);
    }

    [Fact]
    public async Task WhenTheAccountCannotBeUnarchived_TheErrorIsSaid()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Main", archived: true));
        agent.FailsToUpdate = true;

        await list.UnarchiveCommand.ExecuteAsync(list.Accounts[0]);

        Assert.Equal("Failed to unarchive account. Please try again.", list.Banner);
        Assert.True(list.Accounts[0].IsArchived);
    }

    [Fact]
    public async Task ANewTry_ClearsTheErrorOfTheLastOne()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Main"));
        agent.FailsToUpdate = true;
        await list.ArchiveCommand.ExecuteAsync(list.Accounts[0]);

        agent.FailsToUpdate = false;
        await list.ArchiveCommand.ExecuteAsync(list.Accounts[0]);

        Assert.Null(list.Banner);
        Assert.True(list.Accounts[0].IsArchived);
    }

    [Fact]
    public async Task Refresh_ReadsTheAccountsAgain_WithoutTheScreenOfLoading()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Main"));
        agent.Accounts.Add(AnAccount("Savings"));
        var sawLoading = false;
        list.PropertyChanged += (_, e) => sawLoading |= e.PropertyName == nameof(AccountListViewModel.IsLoading);

        await list.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(["Main", "Savings"], list.Accounts.Select(a => a.Name).ToArray());
        Assert.False(sawLoading);
        Assert.False(list.IsLoading);
    }

    [Fact]
    public async Task Refresh_WhenTheAccountsCannotBeRead_SaysSo_AndKeepsTheList()
    {
        var (list, agent) = await LoadedAsync(AnAccount("Main"));
        agent.Fails = true;

        await list.RefreshCommand.ExecuteAsync(null);

        Assert.Equal("Failed to read the accounts. Please try again.", list.Banner);
        Assert.False(list.HasError);
        Assert.Single(list.Accounts);
    }

    [Fact]
    public async Task AfterTheLastAccountIsGone_TheListIsEmpty()
    {
        var account = AnAccount("Main");
        var (list, agent) = await LoadedAsync(account);
        agent.Accounts.Clear();

        await list.RefreshCommand.ExecuteAsync(null);

        Assert.True(list.IsEmpty);
    }
}
