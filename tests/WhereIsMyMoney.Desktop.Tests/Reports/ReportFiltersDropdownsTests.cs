using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The filters of the reports as dropdowns (#107): the search of the accounts, the count of what is chosen in each list, and the popups.</summary>
public class ReportFiltersDropdownsTests
{
    private static readonly Guid Main    = Guid.CreateVersion7();
    private static readonly Guid Cash    = Guid.CreateVersion7();
    private static readonly Guid Savings = Guid.CreateVersion7();
    private static readonly Guid Old     = Guid.CreateVersion7();
    private static readonly Guid Food    = Guid.CreateVersion7();
    private static readonly Guid Cars    = Guid.CreateVersion7();

    private static ReportFilters Loaded()
    {
        var filters = new ReportFilters();
        filters.LoadAccounts(
        [
            new AccountChoice(Main,    "Main account", "EUR"),
            new AccountChoice(Cash,    "Cash",         "CHF"),
            new AccountChoice(Savings, "Savings",      "EUR", IsHidden: true),
            new AccountChoice(Old,     "Old",          "EUR", IsArchived: true),
        ]);
        filters.Load(
        [
            new Category { Id = Food, Name = "Food" },
            new Category { Id = Cars, Name = "Cars" },
        ]);
        return filters;
    }

    private static AccountFilterItem Account(ReportFilters filters, Guid id) => filters.Accounts.Single(a => a.Id == id);

    private static CategoryFilterItem Category(ReportFilters filters, Guid id) => filters.Categories.Single(c => c.Id == id);

    private static IEnumerable<string> ShownAccounts(ReportFilters filters) => filters.Accounts.Where(a => a.IsShown).Select(a => a.Name);

    private static List<string> Told(ReportFilters filters)
    {
        var told = new List<string>();
        filters.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        return told;
    }

    // ── the search of the accounts ──────────────────────────────────────────────────────

    [Fact]
    public void WithoutASearch_EveryAccountIsShown()
    {
        var filters = Loaded();

        Assert.Equal("", filters.AccountSearchText);
        Assert.Equal(["Main account", "Cash", "Savings", "Old"], ShownAccounts(filters));
        Assert.False(filters.AccountsHaveNoMatches);
    }

    [Fact]
    public void ABlankSearch_ShowsEveryAccount()
    {
        var filters = Loaded();

        filters.AccountSearchText = "   ";

        Assert.Equal(4, ShownAccounts(filters).Count());
        Assert.False(filters.AccountsHaveNoMatches);
    }

    [Fact]
    public void TheSearch_ShowsTheAccountsWhoseNamesContainTheText()
    {
        var filters = Loaded();

        filters.AccountSearchText = "ma";

        Assert.Equal(["Main account"], ShownAccounts(filters));
    }

    [Fact]
    public void TheSearch_IgnoresTheCase()
    {
        var filters = Loaded();

        filters.AccountSearchText = "sAvInGs";

        Assert.Equal(["Savings"], ShownAccounts(filters));
    }

    [Fact]
    public void TheSearch_LooksOnlyAtTheName_NotAtTheCurrencyOrTheMark()
    {
        var filters = Loaded();

        filters.AccountSearchText = "CHF";
        Assert.Empty(ShownAccounts(filters));

        filters.AccountSearchText = "hidden";
        Assert.Empty(ShownAccounts(filters));

        filters.AccountSearchText = "archived";
        Assert.Empty(ShownAccounts(filters));
    }

    [Fact]
    public void WhenNothingMatches_TheListIsEmptyAndTheViewIsTold()
    {
        var filters = Loaded();
        var told    = Told(filters);

        filters.AccountSearchText = "zzz";

        Assert.Empty(ShownAccounts(filters));
        Assert.True(filters.AccountsHaveNoMatches);
        Assert.Contains(nameof(ReportFilters.AccountsHaveNoMatches), told);

        filters.AccountSearchText = "";

        Assert.False(filters.AccountsHaveNoMatches);
    }

    [Fact]
    public void WithoutAccounts_ABlankSearchHasNoMatchesToReport_ButATextHas()
    {
        var filters = new ReportFilters();

        Assert.False(filters.AccountsHaveNoMatches);

        filters.AccountSearchText = "x";

        Assert.True(filters.AccountsHaveNoMatches);
    }

    [Fact]
    public void TheSearch_NeverChangesWhatIsChosen()
    {
        var filters = Loaded();
        Account(filters, Savings).IsChecked = true;
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.AccountSearchText = "cash";   // Savings is hidden now, and still chosen

        Assert.True(Account(filters, Savings).IsChecked);
        Assert.False(Account(filters, Savings).IsShown);
        Assert.Contains(Savings, filters.ChosenAccounts.Ids);
        Assert.Equal(1, filters.ActiveCount);

        filters.AccountSearchText = "";

        Assert.Equal(0, changed);
        Assert.True(Account(filters, Savings).IsChecked);
    }

    [Fact]
    public void AReloadedList_FollowsTheSearchThatIsOn()
    {
        var filters = Loaded();
        filters.AccountSearchText = "cash";

        filters.LoadAccounts(
        [
            new AccountChoice(Cash, "Cash",    "CHF"),
            new AccountChoice(Old,  "Old one", "EUR"),
        ]);

        Assert.Equal(["Cash"], ShownAccounts(filters));
    }

    [Fact]
    public void TheSearchOfTheAccounts_IsNotTheSearchOfTheCategories()
    {
        var filters = Loaded();

        filters.AccountSearchText = "cash";

        Assert.Equal("", filters.SearchText);
        Assert.True(Category(filters, Food).IsShown);
        Assert.True(filters.NoCategory.IsShown);

        filters.AccountSearchText = "";
        filters.SearchText        = "food";

        Assert.Equal(4, ShownAccounts(filters).Count());
        Assert.False(filters.AccountsHaveNoMatches);
        Assert.False(Category(filters, Cars).IsShown);
    }

    // ── what is chosen in each list ─────────────────────────────────────────────────────

    [Fact]
    public void NothingChosen_BothCountsAreZero()
    {
        var filters = Loaded();

        Assert.Equal(0, filters.ChosenCategoryCount);
        Assert.Equal(0, filters.ChosenAccountCount);
    }

    [Fact]
    public void TheCountOfTheCategories_CountsTheCategoriesAndNoCategory_NotTheAccounts()
    {
        var filters = Loaded();

        Category(filters, Food).IsChecked = true;
        filters.NoCategory.IsChecked      = true;
        Account(filters, Main).IsChecked  = true;

        Assert.Equal(2, filters.ChosenCategoryCount);
        Assert.Equal(1, filters.ChosenAccountCount);
        Assert.Equal(3, filters.ActiveCount);
    }

    [Fact]
    public void TheCounts_AreToldWhenSomethingIsChosen()
    {
        var filters = Loaded();
        var told    = Told(filters);

        Category(filters, Food).IsChecked = true;
        Assert.Contains(nameof(ReportFilters.ChosenCategoryCount), told);

        Account(filters, Cash).IsChecked = true;
        Assert.Contains(nameof(ReportFilters.ChosenAccountCount), told);
    }

    [Fact]
    public void CategoriesChosenWithTheirSubcategories_AreAllCounted()
    {
        var filters = new ReportFilters();
        var root    = Guid.CreateVersion7();
        var child   = Guid.CreateVersion7();
        filters.Load(
        [
            new Category { Id = root,  Name = "Cars" },
            new Category { Id = child, Name = "Fuel", ParentId = root },
        ]);

        filters.Categories.Single(c => c.Id == root).SelectWithSubcategoriesCommand.Execute(null);

        Assert.Equal(2, filters.ChosenCategoryCount);
    }

    [Fact]
    public void Clear_ZeroesBothCounts()
    {
        var filters = Loaded();
        Category(filters, Food).IsChecked = true;
        Account(filters, Cash).IsChecked  = true;

        filters.ClearCommand.Execute(null);

        Assert.Equal(0, filters.ChosenCategoryCount);
        Assert.Equal(0, filters.ChosenAccountCount);
    }

    [Fact]
    public void AReloadedList_KeepsTheCountsOfWhatStaysChosen()
    {
        var filters = Loaded();
        Account(filters, Cash).IsChecked  = true;
        Account(filters, Main).IsChecked  = true;
        Category(filters, Food).IsChecked = true;

        filters.LoadAccounts([new AccountChoice(Cash, "Cash", "CHF")]);   // Main is gone
        filters.Load([new Category { Id = Cars, Name = "Cars" }]);        // Food is gone

        Assert.Equal(1, filters.ChosenAccountCount);
        Assert.Equal(0, filters.ChosenCategoryCount);
    }

    // ── the popups ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void ThePopups_AreClosedByDefault()
    {
        var filters = new ReportFilters();

        Assert.False(filters.IsCategoriesOpen);
        Assert.False(filters.IsAccountsOpen);
    }

    [Fact]
    public void ClosingThePopupOfTheCategories_ClearsItsSearch_AndKeepsWhatIsChosen()
    {
        var filters = Loaded();
        filters.IsCategoriesOpen          = true;
        filters.SearchText                = "food";
        Category(filters, Food).IsChecked = true;

        Assert.Equal("food", filters.SearchText);   // opened: it stays

        filters.IsCategoriesOpen = false;

        Assert.Equal("", filters.SearchText);
        Assert.True(Category(filters, Cars).IsShown);
        Assert.True(Category(filters, Food).IsChecked);
        Assert.Equal(1, filters.ChosenCategoryCount);
    }

    [Fact]
    public void ClosingThePopupOfTheAccounts_ClearsItsSearch_AndKeepsWhatIsChosen()
    {
        var filters = Loaded();
        filters.IsAccountsOpen           = true;
        filters.AccountSearchText        = "cash";
        Account(filters, Cash).IsChecked = true;

        Assert.Equal("cash", filters.AccountSearchText);   // opened: it stays

        filters.IsAccountsOpen = false;

        Assert.Equal("", filters.AccountSearchText);
        Assert.Equal(4, ShownAccounts(filters).Count());
        Assert.True(Account(filters, Cash).IsChecked);
        Assert.Equal(1, filters.ChosenAccountCount);
    }

    [Fact]
    public void EachPopup_ClearsOnlyItsOwnSearch()
    {
        var filters = Loaded();
        filters.IsCategoriesOpen  = true;
        filters.IsAccountsOpen    = true;
        filters.SearchText        = "food";
        filters.AccountSearchText = "cash";

        filters.IsAccountsOpen = false;

        Assert.Equal("food", filters.SearchText);
        Assert.Equal("",     filters.AccountSearchText);

        filters.IsAccountsOpen = true;
        filters.AccountSearchText = "old";
        filters.IsCategoriesOpen  = false;

        Assert.Equal("",    filters.SearchText);
        Assert.Equal("old", filters.AccountSearchText);
    }

    [Fact]
    public void ClosingThePanel_ClosesBothPopups_AndClearsBothSearches()
    {
        var filters = Loaded();
        filters.IsPanelOpen       = true;
        filters.IsCategoriesOpen  = true;
        filters.IsAccountsOpen    = true;
        filters.SearchText        = "food";
        filters.AccountSearchText = "cash";
        Account(filters, Cash).IsChecked = true;

        filters.TogglePanelCommand.Execute(null);

        Assert.False(filters.IsPanelOpen);
        Assert.False(filters.IsCategoriesOpen);
        Assert.False(filters.IsAccountsOpen);
        Assert.Equal("", filters.SearchText);
        Assert.Equal("", filters.AccountSearchText);
        Assert.True(Account(filters, Cash).IsChecked);
    }

    [Fact]
    public void ClosingThePanel_ClearsTheSearches_EvenWhenNoPopupIsOpen()
    {
        var filters = Loaded();
        filters.IsPanelOpen       = true;
        filters.SearchText        = "food";
        filters.AccountSearchText = "cash";

        filters.IsPanelOpen = false;

        Assert.Equal("", filters.SearchText);
        Assert.Equal("", filters.AccountSearchText);
        Assert.Equal(4, ShownAccounts(filters).Count());
    }

    [Fact]
    public void OpeningThePanel_LeavesThePopupsClosed()
    {
        var filters = Loaded();

        filters.TogglePanelCommand.Execute(null);

        Assert.True(filters.IsPanelOpen);
        Assert.False(filters.IsCategoriesOpen);
        Assert.False(filters.IsAccountsOpen);
    }

    // ── the buttons of the dropdowns ────────────────────────────────────────────────────

    [Fact]
    public void TheButtonOfTheCategories_OpensThePopup_AndAnotherClickClosesIt()
    {
        var filters = Loaded();

        filters.ToggleCategoriesCommand.Execute(null);
        Assert.True(filters.IsCategoriesOpen);
        Assert.False(filters.IsAccountsOpen);

        filters.ToggleCategoriesCommand.Execute(null);
        Assert.False(filters.IsCategoriesOpen);
    }

    [Fact]
    public void TheButtonOfTheAccounts_OpensThePopup_AndAnotherClickClosesIt()
    {
        var filters = Loaded();

        filters.ToggleAccountsCommand.Execute(null);
        Assert.True(filters.IsAccountsOpen);
        Assert.False(filters.IsCategoriesOpen);

        filters.ToggleAccountsCommand.Execute(null);
        Assert.False(filters.IsAccountsOpen);
    }

    [Fact]
    public void ClosingThePopupWithTheButton_ClearsItsSearch()
    {
        var filters = Loaded();
        filters.ToggleAccountsCommand.Execute(null);
        filters.AccountSearchText = "cash";

        filters.ToggleAccountsCommand.Execute(null);

        Assert.Equal("", filters.AccountSearchText);
    }

    [Fact]
    public void TheButtons_KnowWhetherSomethingIsChosenInTheirList()
    {
        var filters = Loaded();
        var told    = Told(filters);

        Assert.False(filters.HasChosenCategories);
        Assert.False(filters.HasChosenAccounts);

        filters.NoCategory.IsChecked = true;
        Assert.True(filters.HasChosenCategories);
        Assert.False(filters.HasChosenAccounts);
        Assert.Contains(nameof(ReportFilters.HasChosenCategories), told);

        Account(filters, Cash).IsChecked = true;
        Assert.True(filters.HasChosenAccounts);
        Assert.Contains(nameof(ReportFilters.HasChosenAccounts), told);

        filters.ClearCommand.Execute(null);
        Assert.False(filters.HasChosenCategories);
        Assert.False(filters.HasChosenAccounts);
    }
}
