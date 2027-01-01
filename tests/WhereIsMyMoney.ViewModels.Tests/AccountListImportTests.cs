using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountListImportTests
{
    private static Account AnAccount(string name, bool hidden = false, bool archived = false) => new()
    {
        Id = Guid.NewGuid(), Name = name, Currency = new Currency { Code = "CHF" }, IsHidden = hidden, IsArchived = archived,
    };

    private static async Task<AccountListViewModel> LoadedAsync(params Account[] accounts)
    {
        var list = Lists.Create(new FakeAccountAgent { Accounts = [.. accounts] }, () => Task.CompletedTask);
        await list.LoadCommand.ExecuteAsync(null);
        return list;
    }

    [Fact]
    public async Task WhileTheAppHasNoImport_TheSheetOffersNone()
    {
        var list = await LoadedAsync(AnAccount("Main"));

        list.OpenActionsCommand.Execute(list.Accounts[0]);

        Assert.Equal(["Edit account…", "Hide", "Archive", "Delete account"], list.Actions.Select(a => a.Label).ToArray());
    }

    [Fact]
    public async Task OfAnActiveAccount_TheSheetOffersTheImportBeforeTheEditing()
    {
        var list = await LoadedAsync(AnAccount("Main"));
        list.OpenImport = _ => { };

        list.OpenActionsCommand.Execute(list.Accounts[0]);

        Assert.Equal(["Import from JSON…", "Edit account…", "Hide", "Archive", "Delete account"], list.Actions.Select(a => a.Label).ToArray());
        Assert.Equal(["Delete account"], list.Actions.Where(a => a.IsDanger).Select(a => a.Label).ToArray());
    }

    [Fact]
    public async Task ForAHiddenAccountAndAnArchivedOne_TheSheetOffersNoImport()
    {
        var list = await LoadedAsync(AnAccount("Secret", hidden: true), AnAccount("Old", archived: true));
        list.OpenImport = _ => { };

        list.OpenActionsCommand.Execute(list.Accounts.Single(a => a.Name == "Secret"));
        Assert.DoesNotContain("Import from JSON…", list.Actions.Select(a => a.Label));

        list.CloseActionsCommand.Execute(null);
        list.OpenActionsCommand.Execute(list.Accounts.Single(a => a.Name == "Old"));
        Assert.DoesNotContain("Import from JSON…", list.Actions.Select(a => a.Label));
    }

    [Fact]
    public async Task TheImportAction_ClosesTheSheet_AndOpensTheImportOfThatAccount()
    {
        var list   = await LoadedAsync(AnAccount("Main"), AnAccount("Other"));
        var opened = new List<AccountListItem>();
        list.OpenImport = opened.Add;
        var item = list.Accounts.Single(a => a.Name == "Other");
        list.OpenActionsCommand.Execute(item);

        await list.Actions.Single(a => a.Label == "Import from JSON…").Command.ExecuteAsync(null);

        Assert.Equal([item], opened);
        Assert.False(list.IsActionsOpen);
    }
}
