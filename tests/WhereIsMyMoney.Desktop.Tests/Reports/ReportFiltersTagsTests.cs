using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The tags in the filters of the reports (#89): the list, the search, what the user chooses, any or all, and what the reports are told.</summary>
public class ReportFiltersTagsTests
{
    private static readonly Guid Holiday = Guid.CreateVersion7();
    private static readonly Guid Work    = Guid.CreateVersion7();
    private static readonly Guid Gift    = Guid.CreateVersion7();
    private static readonly Guid Food    = Guid.CreateVersion7();
    private static readonly Guid Main    = Guid.CreateVersion7();

    private static ReportFilters Loaded()
    {
        var filters = new ReportFilters();
        filters.LoadTags(
        [
            new Tag { Id = Work,    Name = "work" },
            new Tag { Id = Holiday, Name = "Holiday" },
            new Tag { Id = Gift,    Name = "gift", IsArchived = true },
        ]);
        filters.Load([new Category { Id = Food, Name = "Food" }]);
        filters.LoadAccounts([new AccountChoice(Main, "Main", "EUR")]);
        return filters;
    }

    private static TagFilterItem Tag(ReportFilters filters, Guid id) => filters.Tags.Single(t => t.Id == id);

    private static IEnumerable<string> ShownTags(ReportFilters filters) => filters.Tags.Where(t => t.IsShown).Select(t => t.Name);

    private static List<string> Told(ReportFilters filters)
    {
        var told = new List<string>();
        filters.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        return told;
    }

    // ── the list ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void WithoutTags_TheListIsEmpty()
    {
        Assert.Empty(new ReportFilters().Tags);
    }

    [Fact]
    public void TheList_IsInTheOrderOfTheNames_WhateverTheCase()
    {
        var filters = Loaded();

        Assert.Equal(["gift", "Holiday", "work"], filters.Tags.Select(t => t.Name));
    }

    [Fact]
    public void AnArchivedTag_IsMarked_TheOthersAreNot()
    {
        var filters = Loaded();

        Assert.True(Tag(filters, Gift).IsArchived);
        Assert.False(Tag(filters, Holiday).IsArchived);
        Assert.False(Tag(filters, Work).IsArchived);
    }

    [Fact]
    public void EveryTagIsShown_AndNothingIsChosen_AtFirst()
    {
        var filters = Loaded();

        Assert.All(filters.Tags, t => Assert.True(t.IsShown));
        Assert.All(filters.Tags, t => Assert.False(t.IsChecked));
        Assert.True(filters.ChosenTags.IsEmpty);
        Assert.Equal(TagMatch.Any, filters.TagsMatch);
    }

    [Fact]
    public void AReloadedList_KeepsWhatIsChosen_ExceptForTheTagsThatAreGone()
    {
        var filters = Loaded();
        Tag(filters, Holiday).IsChecked = true;
        Tag(filters, Work).IsChecked    = true;

        filters.LoadTags([new Tag { Id = Work, Name = "work" }, new Tag { Id = Gift, Name = "gift" }]);

        Assert.Equal(["gift", "work"], filters.Tags.Select(t => t.Name));
        Assert.Equal(new TagFilter([Work]), filters.ChosenTags);
        Assert.Equal(1, filters.ChosenTagCount);
    }

    [Fact]
    public void ARenamedTag_ShowsItsNewName_AndStaysChosen()
    {
        var filters = Loaded();
        Tag(filters, Work).IsChecked = true;

        filters.LoadTags([new Tag { Id = Work, Name = "job" }]);

        Assert.Equal(["job"], filters.Tags.Select(t => t.Name));
        Assert.True(Tag(filters, Work).IsChecked);
    }

    // ── what is chosen ──────────────────────────────────────────────────────────────────

    [Fact]
    public void TheChosenTags_AreWhatTheReportsAreTold()
    {
        var filters = Loaded();

        Tag(filters, Holiday).IsChecked = true;
        Tag(filters, Gift).IsChecked    = true;

        Assert.Equal(new TagFilter([Holiday, Gift]), filters.ChosenTags);
        Assert.Equal(2, filters.ChosenTagCount);
        Assert.True(filters.HasChosenTags);
    }

    [Fact]
    public void ChoosingATag_TellsTheReportsOnce_AndSoDoesUnchoosingIt()
    {
        var filters = Loaded();
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        Tag(filters, Holiday).IsChecked = true;
        Assert.Equal(1, changed);

        Tag(filters, Holiday).IsChecked = false;
        Assert.Equal(2, changed);
    }

    [Fact]
    public void TheCountAndTheClearButton_FollowTheTags()
    {
        var filters = Loaded();
        var told    = Told(filters);

        Assert.False(filters.HasChosenTags);

        Tag(filters, Work).IsChecked = true;

        Assert.Equal(1, filters.ChosenTagCount);
        Assert.Equal(1, filters.ActiveCount);
        Assert.True(filters.IsActive);
        Assert.True(filters.HasChosenTags);
        Assert.True(filters.ClearCommand.CanExecute(null));
        Assert.Contains(nameof(ReportFilters.ChosenTagCount), told);
        Assert.Contains(nameof(ReportFilters.HasChosenTags), told);
    }

    [Fact]
    public void ActiveCount_CountsTheTagsTogetherWithTheCategoriesAndTheAccounts()
    {
        var filters = Loaded();

        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.Accounts.Single(a => a.Id == Main).IsChecked   = true;
        Tag(filters, Holiday).IsChecked = true;
        Tag(filters, Work).IsChecked    = true;

        Assert.Equal(4, filters.ActiveCount);
    }

    // ── any or all ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheMatch_IsAnyAtFirst_AndTheCommandsChangeIt()
    {
        var filters = Loaded();

        Assert.True(filters.IsMatchAny);
        Assert.False(filters.IsMatchAll);

        filters.MatchAllTagsCommand.Execute(null);
        Assert.Equal(TagMatch.All, filters.TagsMatch);
        Assert.True(filters.IsMatchAll);
        Assert.False(filters.IsMatchAny);

        filters.MatchAnyTagsCommand.Execute(null);
        Assert.Equal(TagMatch.Any, filters.TagsMatch);
        Assert.True(filters.IsMatchAny);
        Assert.False(filters.IsMatchAll);
    }

    [Fact]
    public void TheMatch_IsToldToTheView()
    {
        var filters = Loaded();
        var told    = Told(filters);

        filters.MatchAllTagsCommand.Execute(null);

        Assert.Contains(nameof(ReportFilters.IsMatchAll), told);
        Assert.Contains(nameof(ReportFilters.IsMatchAny), told);
    }

    [Fact]
    public void TheReports_AreToldTheMatchTogetherWithTheTags()
    {
        var filters = Loaded();
        Tag(filters, Holiday).IsChecked = true;
        Tag(filters, Work).IsChecked    = true;

        filters.MatchAllTagsCommand.Execute(null);

        Assert.Equal(new TagFilter([Holiday, Work], TagMatch.All), filters.ChosenTags);
    }

    [Fact]
    public void ChangingTheMatch_WithTagsChosen_TellsTheReports()
    {
        var filters = Loaded();
        Tag(filters, Holiday).IsChecked = true;
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.MatchAllTagsCommand.Execute(null);
        Assert.Equal(1, changed);

        filters.MatchAnyTagsCommand.Execute(null);
        Assert.Equal(2, changed);
    }

    [Fact]
    public void ChoosingTheMatchThatIsAlreadyChosen_TellsNoOne()
    {
        var filters = Loaded();
        Tag(filters, Holiday).IsChecked = true;
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.MatchAnyTagsCommand.Execute(null);

        Assert.Equal(0, changed);
    }

    [Fact]
    public void ChangingTheMatch_WithNoTagChosen_ChangesNothingForTheReports_AndIsNotAFilter()
    {
        var filters = Loaded();
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.MatchAllTagsCommand.Execute(null);

        Assert.Equal(0, changed);
        Assert.True(filters.ChosenTags.IsEmpty);
        Assert.False(filters.IsActive);
        Assert.Equal(0, filters.ActiveCount);
        Assert.False(filters.ClearCommand.CanExecute(null));
    }

    [Fact]
    public void TheMatchThatWasChosenBeforeTheTags_CountsOnceTheyAreChosen()
    {
        var filters = Loaded();
        filters.MatchAllTagsCommand.Execute(null);

        Tag(filters, Holiday).IsChecked = true;
        Tag(filters, Work).IsChecked    = true;

        Assert.Equal(new TagFilter([Holiday, Work], TagMatch.All), filters.ChosenTags);
    }

    // ── Clear ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Clear_EmptiesTheTags_AndSetsTheMatchBackToAny_AndTellsTheReportsOnce()
    {
        var filters = Loaded();
        Tag(filters, Holiday).IsChecked = true;
        Tag(filters, Work).IsChecked    = true;
        filters.MatchAllTagsCommand.Execute(null);
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.ClearCommand.Execute(null);

        Assert.All(filters.Tags, t => Assert.False(t.IsChecked));
        Assert.True(filters.ChosenTags.IsEmpty);
        Assert.Equal(TagMatch.Any, filters.TagsMatch);
        Assert.True(filters.IsMatchAny);
        Assert.Equal(0, filters.ChosenTagCount);
        Assert.False(filters.HasChosenTags);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void Clear_AlsoEmptiesTheCategoriesAndTheAccounts()
    {
        var filters = Loaded();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.Accounts.Single(a => a.Id == Main).IsChecked   = true;
        Tag(filters, Holiday).IsChecked = true;

        filters.ClearCommand.Execute(null);

        Assert.False(filters.IsActive);
        Assert.Equal(0, filters.ActiveCount);
    }

    // ── the search ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void WithoutASearch_EveryTagIsShown()
    {
        var filters = Loaded();

        Assert.Equal("", filters.TagSearchText);
        Assert.Equal(3, ShownTags(filters).Count());
        Assert.False(filters.TagsHaveNoMatches);
    }

    [Fact]
    public void ABlankSearch_ShowsEveryTag()
    {
        var filters = Loaded();

        filters.TagSearchText = "   ";

        Assert.Equal(3, ShownTags(filters).Count());
        Assert.False(filters.TagsHaveNoMatches);
    }

    [Fact]
    public void TheSearch_ShowsTheTagsWhoseNamesContainTheText_IgnoringTheCase()
    {
        var filters = Loaded();

        filters.TagSearchText = "OL";

        Assert.Equal(["Holiday"], ShownTags(filters));

        filters.TagSearchText = "i";

        Assert.Equal(["gift", "Holiday"], ShownTags(filters));
    }

    [Fact]
    public void WhenNothingMatches_TheListIsEmptyAndTheViewIsTold()
    {
        var filters = Loaded();
        var told    = Told(filters);

        filters.TagSearchText = "zzz";

        Assert.Empty(ShownTags(filters));
        Assert.True(filters.TagsHaveNoMatches);
        Assert.Contains(nameof(ReportFilters.TagsHaveNoMatches), told);

        filters.TagSearchText = "";

        Assert.False(filters.TagsHaveNoMatches);
    }

    [Fact]
    public void WithoutTags_ABlankSearchHasNoMatchesToReport_ButATextHas()
    {
        var filters = new ReportFilters();

        Assert.False(filters.TagsHaveNoMatches);

        filters.TagSearchText = "x";

        Assert.True(filters.TagsHaveNoMatches);
    }

    [Fact]
    public void TheSearch_NeverChangesWhatIsChosen()
    {
        var filters = Loaded();
        Tag(filters, Work).IsChecked = true;
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.TagSearchText = "holiday";   // work is hidden now, and still chosen

        Assert.False(Tag(filters, Work).IsShown);
        Assert.True(Tag(filters, Work).IsChecked);
        Assert.Equal(new TagFilter([Work]), filters.ChosenTags);
        Assert.Equal(1, filters.ActiveCount);

        filters.TagSearchText = "";

        Assert.Equal(0, changed);
        Assert.True(Tag(filters, Work).IsChecked);
    }

    [Fact]
    public void AReloadedList_FollowsTheSearchThatIsOn()
    {
        var filters = Loaded();
        filters.TagSearchText = "work";

        filters.LoadTags([new Tag { Id = Work, Name = "work" }, new Tag { Id = Gift, Name = "gift" }]);

        Assert.Equal(["work"], ShownTags(filters));
    }

    [Fact]
    public void TheSearchOfTheTags_IsNotTheSearchOfTheCategoriesOrTheAccounts()
    {
        var filters = Loaded();

        filters.TagSearchText = "work";

        Assert.Equal("", filters.SearchText);
        Assert.Equal("", filters.AccountSearchText);
        Assert.True(filters.Accounts.All(a => a.IsShown));
        Assert.True(filters.NoCategory.IsShown);

        filters.TagSearchText = "";
        filters.SearchText = "zzz";
        filters.AccountSearchText = "zzz";

        Assert.Equal(3, ShownTags(filters).Count());
        Assert.False(filters.TagsHaveNoMatches);
    }

    // ── the popup ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void ThePopup_IsClosedByDefault_AndTheButtonOpensAndClosesIt()
    {
        var filters = Loaded();
        Assert.False(filters.IsTagsOpen);

        filters.ToggleTagsCommand.Execute(null);
        Assert.True(filters.IsTagsOpen);
        Assert.False(filters.IsCategoriesOpen);
        Assert.False(filters.IsAccountsOpen);

        filters.ToggleTagsCommand.Execute(null);
        Assert.False(filters.IsTagsOpen);
    }

    [Fact]
    public void ClosingThePopup_ClearsItsSearch_AndKeepsWhatIsChosen()
    {
        var filters = Loaded();
        filters.IsTagsOpen = true;
        filters.TagSearchText = "work";
        Tag(filters, Work).IsChecked = true;

        Assert.Equal("work", filters.TagSearchText);   // opened: it stays

        filters.IsTagsOpen = false;

        Assert.Equal("", filters.TagSearchText);
        Assert.Equal(3, ShownTags(filters).Count());
        Assert.True(Tag(filters, Work).IsChecked);
    }

    [Fact]
    public void ClosingThePopup_KeepsTheMatch()
    {
        var filters = Loaded();
        filters.IsTagsOpen = true;
        filters.MatchAllTagsCommand.Execute(null);

        filters.IsTagsOpen = false;

        Assert.Equal(TagMatch.All, filters.TagsMatch);
    }

    [Fact]
    public void ClosingThePopupOfTheTags_LeavesTheOtherSearchesAlone()
    {
        var filters = Loaded();
        filters.IsCategoriesOpen  = true;
        filters.IsAccountsOpen    = true;
        filters.IsTagsOpen        = true;
        filters.SearchText        = "food";
        filters.AccountSearchText = "main";
        filters.TagSearchText     = "work";

        filters.IsTagsOpen = false;

        Assert.Equal("food", filters.SearchText);
        Assert.Equal("main", filters.AccountSearchText);
        Assert.Equal("", filters.TagSearchText);
    }

    [Fact]
    public void ClosingAnotherPopup_LeavesTheSearchOfTheTagsAlone()
    {
        var filters = Loaded();
        filters.IsCategoriesOpen = true;
        filters.IsAccountsOpen   = true;
        filters.IsTagsOpen       = true;
        filters.TagSearchText    = "work";

        filters.IsCategoriesOpen = false;
        filters.IsAccountsOpen   = false;

        Assert.Equal("work", filters.TagSearchText);
    }

    [Fact]
    public void ClosingThePanel_ClosesThePopupOfTheTags_AndClearsItsSearch_EvenWhenItWasNotOpen()
    {
        var filters = Loaded();
        filters.IsPanelOpen   = true;
        filters.IsTagsOpen    = true;
        filters.TagSearchText = "work";
        Tag(filters, Work).IsChecked = true;

        filters.TogglePanelCommand.Execute(null);

        Assert.False(filters.IsTagsOpen);
        Assert.Equal("", filters.TagSearchText);
        Assert.True(Tag(filters, Work).IsChecked);

        filters.IsPanelOpen   = true;
        filters.TagSearchText = "gift";   // typed with no popup open

        filters.IsPanelOpen = false;

        Assert.Equal("", filters.TagSearchText);
    }
}
