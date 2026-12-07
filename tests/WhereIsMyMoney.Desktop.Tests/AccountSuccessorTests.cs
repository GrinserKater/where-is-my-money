using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// Which account is opened when the open account is deleted. A sidebar is written as lists separated by spaces: "N:ab" is a group of
/// not hidden accounts a and b, "H:" the hidden accounts, "A:" the archived ones (a list may be empty). The groups come first.
/// </summary>
public class AccountSuccessorTests
{
    private static Guid Id(char name) => new(new string(name, 32));

    private static char? Successor(string sidebar, char deleted)
    {
        var blocks = sidebar.Split(' ').Select(list => new SidebarBlock(
            list[0] switch { 'N' => SidebarSection.NotHidden, 'H' => SidebarSection.Hidden, _ => SidebarSection.Archived },
            list[2..].Select(Id).ToList())).ToList();

        var found = AccountSuccessor.Find(Id(deleted), blocks);
        return found is null ? null : found.Value.ToString("N")[0];
    }

    // ── The same list ───────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("N:abc", 'b', 'a')]   // the one above
    [InlineData("N:abc", 'c', 'b')]
    [InlineData("N:abc", 'a', 'b')]   // none above: the one below
    [InlineData("N:ab",  'a', 'b')]
    [InlineData("H:abc", 'b', 'a')]
    [InlineData("H:abc", 'a', 'b')]
    [InlineData("A:abc", 'c', 'b')]
    [InlineData("A:abc", 'a', 'b')]
    public void InTheSameList_TheAccountAboveIsOpened_ElseTheOneBelow(string sidebar, char deleted, char expected)
    {
        Assert.Equal(expected, Successor(sidebar, deleted));
    }

    [Fact]
    public void AnAccountOfTheSameList_IsPreferredToAnAccountOfAnotherGroup()
    {
        Assert.Equal('c', Successor("N:ab N:cd N:ef", 'd'));
        Assert.Equal('d', Successor("N:ab N:cd N:ef", 'c'));
    }

    // ── Another group ───────────────────────────────────────────────────────────────────

    [Fact]
    public void WhenTheGroupHasNoOtherAccount_TheLastAccountOfTheNearestGroupAboveIsOpened()
    {
        Assert.Equal('b', Successor("N:ab N:c", 'c'));
        Assert.Equal('d', Successor("N:ab N:cd N:e", 'e'));   // the nearest group, not the first one
    }

    [Fact]
    public void TheGroupsWithoutAccounts_AreSkipped()
    {
        Assert.Equal('b', Successor("N:ab N: N: N:c", 'c'));
        Assert.Equal('b', Successor("N: N:a N: N:bc", 'a'));   // none above: the first account below
    }

    [Fact]
    public void WhenNoGroupAboveHasAnAccount_TheFirstAccountOfTheNearestGroupBelowIsOpened()
    {
        Assert.Equal('b', Successor("N:a N:bc N:de", 'a'));
        Assert.Equal('b', Successor("N: N:a N:bc", 'a'));   // "Ungrouped" without accounts, the first group, is skipped too
    }

    [Fact]
    public void AnotherGroupOfNotHiddenAccounts_IsPreferredToTheHiddenAndTheArchivedOnes()
    {
        Assert.Equal('b', Successor("N:ab N:c H:d A:e", 'c'));
        Assert.Equal('b', Successor("N:a N:bc H:d A:e", 'a'));
    }

    // ── Another kind of accounts ────────────────────────────────────────────────────────

    [Fact]
    public void AfterTheLastHiddenAccount_TheLastAccountOfTheLastGroupWithAnAccountIsOpened()
    {
        Assert.Equal('d', Successor("N:ab N:cd H:e", 'e'));
        Assert.Equal('c', Successor("N:a N:bc N: H:d A:e", 'd'));
    }

    [Fact]
    public void AfterTheLastHiddenAccount_WithNoNotHiddenAccount_TheFirstArchivedOneIsOpened()
    {
        Assert.Equal('b', Successor("N: H:a A:bc", 'a'));
    }

    [Fact]
    public void AfterTheLastArchivedAccount_NotHiddenComesBeforeHidden_EvenWhenHiddenIsNearer()
    {
        Assert.Equal('b', Successor("N:a N:b H:cd A:e", 'e'));
    }

    [Fact]
    public void AfterTheLastArchivedAccount_WithNoNotHiddenAccount_TheLastHiddenOneIsOpened()
    {
        Assert.Equal('b', Successor("N: H:ab A:c", 'c'));
    }

    [Fact]
    public void AfterTheLastNotHiddenAccount_TheFirstHiddenOneIsOpened()
    {
        Assert.Equal('b', Successor("N:a H:bc A:de", 'a'));
    }

    [Fact]
    public void ForAKindBelowThePlaceOfTheDeletedOne_TheFirstAccountOfItsFirstListIsOpened()
    {
        // not a layout of the sidebar, but the rule does not depend on which kind is where
        Assert.Equal('b', Successor("H:a N:bc N:d", 'a'));
    }

    [Fact]
    public void AfterTheLastNotHiddenAccount_WithNoHiddenAccount_TheFirstArchivedOneIsOpened()
    {
        Assert.Equal('b', Successor("N:a H: A:bc", 'a'));
    }

    // ── Nothing to open ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("N:a")]
    [InlineData("N: N:a N:")]
    [InlineData("N:a H: A:")]
    public void WhenNoOtherAccountIsLeft_NothingIsOpened(string sidebar)
    {
        Assert.Null(Successor(sidebar, 'a'));
    }

    [Theory]
    [InlineData("H:a")]
    [InlineData("N: H: A:a")]
    public void WhenTheOnlyAccountIsHiddenOrArchived_NothingIsOpened(string sidebar)
    {
        Assert.Null(Successor(sidebar, 'a'));
    }

    [Fact]
    public void AnAccountThatIsNotInTheSidebar_HasNoSuccessor()
    {
        Assert.Null(Successor("N:ab H:c", 'f'));
    }
}
