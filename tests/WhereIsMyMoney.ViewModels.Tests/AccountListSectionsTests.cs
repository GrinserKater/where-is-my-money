using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountListSectionsTests
{
    private static readonly AccountGroup Cash   = new() { Id = Guid.NewGuid(), Name = "Cash", SortOrder = 2 };
    private static readonly AccountGroup Banks  = new() { Id = Guid.NewGuid(), Name = "Banks", SortOrder = 1 };
    private static readonly AccountGroup Unused = new() { Id = Guid.NewGuid(), Name = "Travel", SortOrder = 3 };

    private static Account AnAccount(string name, AccountGroup? group = null, bool hidden = false, bool archived = false, decimal initial = 0m, string currency = "PLN") => new()
    {
        Id             = Guid.NewGuid(),
        Name           = name,
        Currency       = new Currency { Code = currency },
        Group          = group,
        IsHidden       = hidden,
        IsArchived     = archived,
        InitialBalance = initial,
    };

    private static async Task<(AccountListViewModel List, FakeAccountAgent Accounts, FakeTransactionAgent Transactions)> LoadedAsync(params Account[] accounts)
    {
        var agent        = new FakeAccountAgent { Accounts = [.. accounts] };
        var groups       = new FakeGroupAgent { Groups = [Cash, Banks, Unused] };
        var transactions = new FakeTransactionAgent();
        var list         = Lists.Create(agent, () => Task.CompletedTask, groups, transactions);
        await list.LoadCommand.ExecuteAsync(null);
        return (list, agent, transactions);
    }

    private static string[] Titles(AccountListViewModel list) => list.Sections.Select(s => s.Title).ToArray();

    [Fact]
    public async Task TheGroupsComeInTheirOrder_EachWithItsAccounts_AndAGroupWithoutAccountsIsThereToo()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash), AnAccount("Mbank", Banks), AnAccount("Ing", Banks));

        Assert.Equal(["Banks", "Cash", "Travel"], Titles(list));
        Assert.Equal(["Mbank", "Ing"], list.Sections[0].Accounts.Select(a => a.Name).ToArray());
        Assert.Equal(["Wallet"], list.Sections[1].Accounts.Select(a => a.Name).ToArray());
        Assert.True(list.Sections[2].IsEmptyGroup);
        Assert.Equal("No accounts yet", AccountSectionViewModel.EmptyGroupText);
        Assert.False(list.Sections[0].IsEmptyGroup);
        Assert.All(list.Sections, s => Assert.Equal(AccountSectionKind.Group, s.Kind));
    }

    [Fact]
    public async Task AccountsWithoutAGroup_AreListedUnderUngrouped_AfterTheGroups_AndOnlyWhenThereAreSome()
    {
        var (without, _, _) = await LoadedAsync(AnAccount("Wallet", Cash));
        Assert.DoesNotContain(AccountSectionKind.Ungrouped, without.Sections.Select(s => s.Kind));

        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash), AnAccount("Loose"));

        Assert.Equal(["Banks", "Cash", "Travel", "Ungrouped"], Titles(list));
        Assert.Equal(["Loose"], list.Sections[^1].Accounts.Select(a => a.Name).ToArray());
        Assert.Equal(AccountSectionKind.Ungrouped, list.Sections[^1].Kind);
    }

    [Fact]
    public async Task HiddenAndArchivedAccounts_AreInTheirOwnSections_NotInTheirGroups()
    {
        var (list, _, _) = await LoadedAsync(
            AnAccount("Wallet", Cash), AnAccount("Secret", Cash, hidden: true), AnAccount("Old", Cash, archived: true));

        Assert.Equal(["Wallet"], list.Sections.Single(s => s.Title == "Cash").Accounts.Select(a => a.Name).ToArray());
        Assert.Equal(["Secret"], list.Sections.Single(s => s.Kind == AccountSectionKind.Hidden).Accounts.Select(a => a.Name).ToArray());
        Assert.Equal(["Old"], list.Sections.Single(s => s.Kind == AccountSectionKind.Archived).Accounts.Select(a => a.Name).ToArray());
        Assert.Equal(["Hidden", "Archived"], Titles(list)[^2..]);
    }

    [Fact]
    public async Task AnAccountThatIsHiddenAndArchived_IsListedAmongTheHiddenOnes_AsOnTheDesktop()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Both", Cash, hidden: true, archived: true));

        Assert.Equal(["Both"], list.Sections.Single(s => s.Kind == AccountSectionKind.Hidden).Accounts.Select(a => a.Name).ToArray());
        Assert.DoesNotContain(list.Sections, s => s.Kind == AccountSectionKind.Archived);
    }

    [Fact]
    public async Task TheHiddenAndArchivedSections_AreFolded_AndTheOthersAreNot()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash), AnAccount("Loose"), AnAccount("Secret", hidden: true), AnAccount("Old", archived: true));

        Assert.All(list.Sections.Where(s => s.Kind is AccountSectionKind.Group or AccountSectionKind.Ungrouped), s => Assert.True(s.IsExpanded));
        Assert.All(list.Sections.Where(s => s.Kind is AccountSectionKind.Hidden or AccountSectionKind.Archived), s => Assert.False(s.IsExpanded));
    }

    [Fact]
    public async Task ASectionIsFoldedAndUnfolded_AndStaysSoWhenTheListIsReadAgain()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash), AnAccount("Old", archived: true));
        var cash     = list.Sections.Single(s => s.Title == "Cash");
        var archived = list.Sections.Single(s => s.Kind == AccountSectionKind.Archived);

        cash.ToggleCommand.Execute(null);
        archived.ToggleCommand.Execute(null);
        Assert.False(cash.IsExpanded);
        Assert.True(archived.IsExpanded);

        await list.RefreshCommand.ExecuteAsync(null);

        Assert.False(list.Sections.Single(s => s.Title == "Cash").IsExpanded);
        Assert.True(list.Sections.Single(s => s.Kind == AccountSectionKind.Archived).IsExpanded);
    }

    [Fact]
    public async Task AnAccountOfAGroupThatCannotBeRead_IsListedAsUngrouped_AndTheListStillWorks()
    {
        var agent  = new FakeAccountAgent { Accounts = [AnAccount("Wallet", Cash)] };
        var groups = new FakeGroupAgent { FailsToFetch = true };
        var list   = Lists.Create(agent, () => Task.CompletedTask, groups);

        await list.LoadCommand.ExecuteAsync(null);

        Assert.False(list.HasError);
        Assert.Equal(["Ungrouped"], Titles(list));
    }

    // ── Balances ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheBalanceOfAnAccount_IsItsOpeningBalancePlusItsTransactions()
    {
        var wallet = AnAccount("Wallet", Cash, initial: 100m);
        var other  = AnAccount("Other", Cash, initial: 5m);
        var agent  = new FakeAccountAgent { Accounts = [wallet, other] };
        var transactions = new FakeTransactionAgent();
        transactions.Sums[wallet.Id] = -30.5m;
        var list = Lists.Create(agent, () => Task.CompletedTask, new FakeGroupAgent { Groups = [Cash] }, transactions);

        await list.LoadCommand.ExecuteAsync(null);

        Assert.Equal(69.5m, list.Accounts[0].Balance);
        Assert.Equal(5m, list.Accounts[1].Balance);
        Assert.Equal(69.5m, list.Sections[0].Accounts[0].Balance);
    }

    [Fact]
    public async Task WhenTheSumsCannotBeRead_TheBalancesAreTheOpeningBalances_AndTheListStillWorks()
    {
        var wallet = AnAccount("Wallet", Cash, initial: 100m);
        var agent  = new FakeAccountAgent { Accounts = [wallet] };
        var transactions = new FakeTransactionAgent { FailsToSum = true };
        var list = Lists.Create(agent, () => Task.CompletedTask, new FakeGroupAgent { Groups = [Cash] }, transactions);

        await list.LoadCommand.ExecuteAsync(null);

        Assert.False(list.HasError);
        Assert.Equal(100m, list.Accounts[0].Balance);
    }

    // ── Hide, show and the sheet of actions ─────────────────────────────────────────────

    [Fact]
    public async Task Hide_HidesTheAccount_AndItMovesToTheHiddenSection()
    {
        var (list, agent, _) = await LoadedAsync(AnAccount("Wallet", Cash));

        await list.HideCommand.ExecuteAsync(list.Accounts[0]);

        Assert.True(Assert.Single(agent.Updated).IsHidden);
        Assert.Equal("Hidden", Titles(list)[^1]);
        Assert.Empty(list.Sections.Single(s => s.Title == "Cash").Accounts);
    }

    [Fact]
    public async Task Unhide_ShowsTheAccountAgain()
    {
        var (list, agent, _) = await LoadedAsync(AnAccount("Wallet", Cash, hidden: true));

        await list.UnhideCommand.ExecuteAsync(list.Accounts[0]);

        Assert.False(Assert.Single(agent.Updated).IsHidden);
        Assert.DoesNotContain(list.Sections, s => s.Kind == AccountSectionKind.Hidden);
        Assert.Single(list.Sections.Single(s => s.Title == "Cash").Accounts);
    }

    [Fact]
    public async Task WhenAnAccountCannotBeHiddenOrShown_TheBannerSaysSo_AndTheListStays()
    {
        var (list, agent, _) = await LoadedAsync(AnAccount("Wallet", Cash), AnAccount("Secret", hidden: true));
        agent.FailsToUpdate = true;

        await list.HideCommand.ExecuteAsync(list.Accounts[0]);
        Assert.Equal("Failed to hide account. Please try again.", list.Banner);

        await list.UnhideCommand.ExecuteAsync(list.Accounts[1]);
        Assert.Equal("Failed to show account. Please try again.", list.Banner);
        Assert.False(list.HasError);
        Assert.Equal(2, list.Accounts.Count);

        list.DismissBannerCommand.Execute(null);
        Assert.Null(list.Banner);
        Assert.False(list.HasBanner);
    }

    [Fact]
    public async Task TheSheetOfAnActiveAccount_OffersHideAndArchive()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash));

        list.OpenActionsCommand.Execute(list.Accounts[0]);

        Assert.True(list.IsActionsOpen);
        Assert.Equal(["Edit account…", "Hide", "Archive", "Delete account"], list.Actions.Select(a => a.Label).ToArray());
    }

    [Fact]
    public async Task TheSheetOfAHiddenAccount_OffersUnhide_AndOfAnArchivedOne_Unarchive()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Secret", hidden: true), AnAccount("Old", archived: true));

        list.OpenActionsCommand.Execute(list.Accounts[0]);
        Assert.Equal(["Unhide", "Edit account…", "Delete account"], list.Actions.Select(a => a.Label).ToArray());

        list.OpenActionsCommand.Execute(list.Accounts[1]);
        Assert.Equal(["Unarchive"], list.Actions.Select(a => a.Label).ToArray());
    }

    [Fact]
    public async Task ChoosingAnAction_ClosesTheSheet_AndDoesIt()
    {
        var (list, agent, _) = await LoadedAsync(AnAccount("Wallet", Cash));
        list.OpenActionsCommand.Execute(list.Accounts[0]);

        await list.Actions[2].Command.ExecuteAsync(null);   // Archive

        Assert.False(list.IsActionsOpen);
        Assert.True(Assert.Single(agent.Updated).IsArchived);
        Assert.Empty(list.Actions);
    }

    [Fact]
    public async Task CloseActions_ClosesTheSheetWithoutDoingAnything()
    {
        var (list, agent, _) = await LoadedAsync(AnAccount("Wallet", Cash));
        list.OpenActionsCommand.Execute(list.Accounts[0]);

        list.CloseActionsCommand.Execute(null);

        Assert.False(list.IsActionsOpen);
        Assert.Empty(agent.Updated);
    }

    [Fact]
    public async Task Back_ClosesTheOpenSheetFirst_AndSaysItIsDone()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash));
        Assert.False(list.TryGoBack());

        list.OpenActionsCommand.Execute(list.Accounts[0]);

        Assert.True(list.TryGoBack());
        Assert.False(list.IsActionsOpen);
        Assert.False(list.TryGoBack());
    }

    [Fact]
    public async Task ReadingTheListAgain_ClosesTheSheet_BecauseItsAccountMayBeGone()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash));
        list.OpenActionsCommand.Execute(list.Accounts[0]);

        await list.RefreshCommand.ExecuteAsync(null);

        Assert.False(list.IsActionsOpen);
    }

    [Theory]
    [InlineData(null, "main", "M")]
    [InlineData("", "łódź", "Ł")]
    [InlineData("card", "Main", "💳")]
    [InlineData("house", "Main", "🏠")]
    [InlineData("person", "Main", "👤")]
    [InlineData("apps", "Main", "▦")]
    [InlineData("🎁", "Main", "🎁")]
    public void TheIconOfARow_IsTheEmoji_ASymbolOfAReadyMadeIcon_OrTheFirstLetter(string? icon, string name, string expected)
    {
        var item = new AccountListItem(new Account { Id = Guid.NewGuid(), Name = name, Icon = icon });

        Assert.Equal(expected, item.IconText);
    }

    [Fact]
    public async Task OnlyTheDeletion_IsDestructive_InTheSheet()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash));
        list.OpenActionsCommand.Execute(list.Accounts[0]);

        Assert.Equal(["Delete account"], list.Actions.Where(a => a.IsDanger).Select(a => a.Label).ToArray());
    }

    [Fact]
    public async Task Add_OpensTheFormOfANewAccount()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash));
        var opened = new List<Account?>();
        list.OpenEditor = opened.Add;

        list.AddAccountCommand.Execute(null);

        Assert.Equal([null], opened);
    }

    [Fact]
    public async Task EditInTheSheet_ClosesTheSheet_AndOpensTheFormOfThatAccount()
    {
        var wallet = AnAccount("Wallet", Cash);
        var (list, agent, _) = await LoadedAsync(wallet);
        var opened = new List<Account?>();
        list.OpenEditor = opened.Add;
        list.OpenActionsCommand.Execute(list.Accounts[0]);

        await list.Actions[0].Command.ExecuteAsync(null);   // Edit account…

        Assert.Equal([wallet], opened);
        Assert.False(list.IsActionsOpen);
        Assert.Empty(agent.Updated);
    }

    [Fact]
    public async Task AnArchivedAccount_CannotBeEdited_UntilItIsTakenOutOfTheArchive()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Old", archived: true));

        list.OpenActionsCommand.Execute(list.Accounts[0]);

        Assert.DoesNotContain("Edit account…", list.Actions.Select(a => a.Label));
    }

    [Fact]
    public async Task WithoutAnApp_AddAndEditDoNothing()
    {
        var (list, _, _) = await LoadedAsync(AnAccount("Wallet", Cash));
        list.OpenActionsCommand.Execute(list.Accounts[0]);

        list.AddAccountCommand.Execute(null);
        await list.Actions[0].Command.ExecuteAsync(null);

        Assert.False(list.IsActionsOpen);
    }
}
