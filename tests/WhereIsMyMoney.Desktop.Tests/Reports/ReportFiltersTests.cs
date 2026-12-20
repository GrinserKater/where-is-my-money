using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The filters of the reports (#87): the list of the categories, what the user chooses, and what the reports are told.</summary>
public class ReportFiltersTests
{
    private static readonly Guid Cars    = Guid.CreateVersion7();
    private static readonly Guid Fuel    = Guid.CreateVersion7();
    private static readonly Guid Repairs = Guid.CreateVersion7();
    private static readonly Guid Food    = Guid.CreateVersion7();
    private static readonly Guid Old     = Guid.CreateVersion7();

    private static Category Make(Guid id, string name, Guid? parent = null, bool archived = false) =>
        new() { Id = id, Name = name, ParentId = parent, IsArchived = archived };

    private static ReportFilters Loaded()
    {
        var filters = new ReportFilters();
        filters.Load(
        [
            Make(Repairs, "Repairs", Cars),
            Make(Food, "Food"),
            Make(Cars, "Cars"),
            Make(Fuel, "Fuel", Cars),
            Make(Old, "Old", archived: true),
        ]);
        return filters;
    }

    private static CategoryFilterItem Item(ReportFilters filters, Guid id) => filters.Categories.Single(c => c.Id == id);

    // ── the list ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheList_IsOrderedByNameWithTheSubcategoriesUnderTheirCategory()
    {
        var filters = Loaded();

        // roots by name (Cars, Food, Old), the subcategories by name right after their category
        Assert.Equal(["Cars", "Fuel", "Repairs", "Food", "Old"], filters.Categories.Select(c => c.Name));
    }

    [Fact]
    public void TheSubcategories_AreIndented()
    {
        var filters = Loaded();

        Assert.Equal(0, Item(filters, Cars).Depth);
        Assert.Equal(1, Item(filters, Fuel).Depth);
        Assert.Equal(1, Item(filters, Repairs).Depth);
        Assert.Equal(0, Item(filters, Food).Depth);
    }

    [Fact]
    public void ACategoryWithSubcategories_IsToldSo()
    {
        var filters = Loaded();

        Assert.True(Item(filters, Cars).HasSubcategories);
        Assert.False(Item(filters, Fuel).HasSubcategories);
        Assert.False(Item(filters, Food).HasSubcategories);
    }

    [Fact]
    public void AnArchivedCategory_IsOfferedWithTheMark()
    {
        var filters = Loaded();

        Assert.True(Item(filters, Old).IsArchived);
        Assert.False(Item(filters, Cars).IsArchived);
    }

    [Fact]
    public void ASubcategoryWhoseCategoryIsGone_IsListedAsACategory()
    {
        var filters = new ReportFilters();
        filters.Load([Make(Fuel, "Fuel", Cars)]);

        var item = Assert.Single(filters.Categories);
        Assert.Equal(0, item.Depth);
    }

    [Fact]
    public void TheEntryNoCategory_IsThereAlways()
    {
        var empty = new ReportFilters();

        Assert.Equal("No category", empty.NoCategory.Name);
        Assert.Empty(empty.Categories);
    }

    [Fact]
    public void TheSubcategories_AreIndentedByTheirDepth_AndTheCategoriesOfTheTopLevelAreNot()
    {
        var grandchild = Guid.CreateVersion7();
        var filters    = new ReportFilters();
        filters.Load([Make(Cars, "Cars"), Make(Fuel, "Fuel", Cars), Make(grandchild, "Diesel", Fuel)]);

        Assert.Equal(0, Item(filters, Cars).IndentWidth);
        Assert.True(Item(filters, Fuel).IndentWidth > 0);
        Assert.Equal(2 * Item(filters, Fuel).IndentWidth, Item(filters, grandchild).IndentWidth);
        Assert.Equal(0, filters.NoCategory.IndentWidth);
    }

    // ── the panel ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void ThePanel_IsClosedAtFirst_AndTheButtonOpensAndClosesIt()
    {
        var filters = Loaded();
        var told    = new List<string?>();
        filters.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        Assert.False(filters.IsPanelOpen);

        filters.TogglePanelCommand.Execute(null);
        Assert.True(filters.IsPanelOpen);
        Assert.Contains(nameof(ReportFilters.IsPanelOpen), told);

        filters.TogglePanelCommand.Execute(null);
        Assert.False(filters.IsPanelOpen);
    }

    [Fact]
    public void OpeningThePanel_ChangesNothingThatTheReportsCount()
    {
        var filters = Loaded();
        var count   = 0;
        filters.FiltersChanged += (_, _) => count++;

        filters.TogglePanelCommand.Execute(null);

        Assert.Equal(0, count);
    }

    [Fact]
    public void Clear_LeavesThePanelAsItWas()
    {
        var filters = Loaded();
        filters.TogglePanelCommand.Execute(null);
        Item(filters, Food).IsChecked = true;

        filters.ClearCommand.Execute(null);

        Assert.True(filters.IsPanelOpen);
    }

    // ── the search ──────────────────────────────────────────────────────────────────────

    private static string[] Shown(ReportFilters filters) =>
        filters.Categories.Where(c => c.IsShown).Select(c => c.Name).ToArray();

    [Fact]
    public void WithoutASearch_EverythingIsShown()
    {
        var filters = Loaded();

        Assert.Equal("", filters.SearchText);
        Assert.Equal(["Cars", "Fuel", "Repairs", "Food", "Old"], Shown(filters));
        Assert.True(filters.NoCategory.IsShown);
        Assert.False(filters.HasNoMatches);
    }

    [Fact]
    public void TheSearch_ShowsTheEntriesWhoseNamesContainTheText()
    {
        var filters = Loaded();

        filters.SearchText = "oo";

        Assert.Equal(["Food"], Shown(filters));
        Assert.False(filters.NoCategory.IsShown);
    }

    [Fact]
    public void TheSearch_IgnoresTheCaseOfTheLetters()
    {
        var filters = Loaded();

        filters.SearchText = "fOOD";

        Assert.Equal(["Food"], Shown(filters));
    }

    [Fact]
    public void ATextOfSpacesOnly_IsNoSearch()
    {
        var filters = Loaded();

        filters.SearchText = "   ";

        Assert.Equal(5, Shown(filters).Length);
        Assert.True(filters.NoCategory.IsShown);
        Assert.False(filters.HasNoMatches);
    }

    [Fact]
    public void AMatchingCategory_IsShownWithAllItsSubcategories()
    {
        var filters = Loaded();

        filters.SearchText = "cars";

        Assert.Equal(["Cars", "Fuel", "Repairs"], Shown(filters));
    }

    [Fact]
    public void AMatchingSubcategory_IsShownWithTheCategoryAboveIt_ButNotWithItsSiblings()
    {
        var filters = Loaded();

        filters.SearchText = "fuel";

        Assert.Equal(["Cars", "Fuel"], Shown(filters));
    }

    [Fact]
    public void AMatchInTheMiddle_IsShownWithItsCategoriesAboveAndItsSubcategoriesBelow()
    {
        var grandchild = Guid.CreateVersion7();
        var other      = Guid.CreateVersion7();
        var filters    = new ReportFilters();
        filters.Load([Make(Cars, "Cars"), Make(Fuel, "Fuel", Cars), Make(grandchild, "Diesel", Fuel), Make(other, "Petrol", Fuel), Make(Food, "Food")]);

        filters.SearchText = "fuel";

        Assert.Equal(["Cars", "Fuel", "Diesel", "Petrol"], Shown(filters));
    }

    [Fact]
    public void AMatchDeepDown_IsShownWithTheWholeChainAboveIt()
    {
        var grandchild = Guid.CreateVersion7();
        var filters    = new ReportFilters();
        filters.Load([Make(Cars, "Cars"), Make(Fuel, "Fuel", Cars), Make(grandchild, "Diesel", Fuel), Make(Food, "Food")]);

        filters.SearchText = "diesel";

        Assert.Equal(["Cars", "Fuel", "Diesel"], Shown(filters));
    }

    [Fact]
    public void TheEntryNoCategory_TakesPartInTheSearch()
    {
        var filters = Loaded();

        filters.SearchText = "no cat";
        Assert.True(filters.NoCategory.IsShown);
        Assert.Empty(Shown(filters));

        filters.SearchText = "fo";
        Assert.False(filters.NoCategory.IsShown);
    }

    [Fact]
    public void WhenNothingMatches_TheListIsToldSo()
    {
        var filters = Loaded();
        var told    = new List<string?>();
        filters.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        filters.SearchText = "zzz";

        Assert.Empty(Shown(filters));
        Assert.False(filters.NoCategory.IsShown);
        Assert.True(filters.HasNoMatches);
        Assert.Contains(nameof(ReportFilters.HasNoMatches), told);

        filters.SearchText = "";
        Assert.False(filters.HasNoMatches);
    }

    [Fact]
    public void WhenOnlyNoCategoryMatches_TheListIsNotEmpty()
    {
        var filters = Loaded();

        filters.SearchText = "no cat";

        Assert.False(filters.HasNoMatches);
    }

    [Fact]
    public void TheEntries_AreToldWhenTheyAppearOrDisappear()
    {
        var filters = Loaded();
        var food    = Item(filters, Food);
        var told    = new List<string?>();
        food.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        filters.SearchText = "cars";
        Assert.Contains(nameof(CategoryFilterItem.IsShown), told);
        Assert.False(food.IsShown);

        filters.SearchText = "";
        Assert.True(food.IsShown);
    }

    [Fact]
    public void TheSearch_ChangesNothingThatIsChosen_AndTellsTheReportsNothing()
    {
        var filters = Loaded();
        Item(filters, Food).IsChecked = true;
        filters.NoCategory.IsChecked  = true;
        var count = 0;
        filters.FiltersChanged += (_, _) => count++;

        filters.SearchText = "cars";   // Food and No category are hidden now

        Assert.False(Item(filters, Food).IsShown);
        Assert.True(Item(filters, Food).IsChecked);
        Assert.Equal(2, filters.ActiveCount);
        Assert.Equal(new CategoryFilter([Food], includeNone: true), filters.ChosenCategories);
        Assert.Equal(0, count);

        filters.SearchText = "";
        Assert.True(Item(filters, Food).IsChecked);
    }

    [Fact]
    public void WithSubcategories_ReachesTheHiddenSubcategoriesToo()
    {
        var filters = Loaded();
        filters.SearchText = "fuel";   // Repairs is hidden

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);

        Assert.Equal(new CategoryFilter([Cars, Fuel, Repairs], includeNone: false), filters.ChosenCategories);
    }

    [Fact]
    public void ClosingThePanel_ClearsTheSearch_AndOpeningItDoesNot()
    {
        var filters = Loaded();
        filters.TogglePanelCommand.Execute(null);
        filters.SearchText = "fuel";

        Assert.Equal("fuel", filters.SearchText);   // opened: it stays

        filters.TogglePanelCommand.Execute(null);

        Assert.Equal("", filters.SearchText);
        Assert.Equal(5, Shown(filters).Length);
        Assert.True(filters.NoCategory.IsShown);
    }

    [Fact]
    public void ClosingThePanel_WithoutASearch_ChangesNothing()
    {
        var filters = Loaded();
        filters.TogglePanelCommand.Execute(null);

        filters.TogglePanelCommand.Execute(null);

        Assert.Equal("", filters.SearchText);
    }

    [Fact]
    public void LoadingAgain_KeepsTheSearch_AndAppliesItToTheNewList()
    {
        var filters = Loaded();
        filters.SearchText = "fo";
        var travel = Guid.CreateVersion7();

        filters.Load([Make(Food, "Food"), Make(travel, "Cheap food abroad"), Make(Cars, "Cars")]);

        Assert.Equal("fo", filters.SearchText);
        Assert.Equal(["Cheap food abroad", "Food"], Shown(filters).OrderBy(n => n).ToArray());
        Assert.False(Item(filters, Cars).IsShown);
    }

    // ── nothing chosen ──────────────────────────────────────────────────────────────────

    [Fact]
    public void WithNothingChosen_NoFilterIsActive_AndTheReportsCountEverything()
    {
        var filters = Loaded();

        Assert.False(filters.IsActive);
        Assert.Equal(0, filters.ActiveCount);
        Assert.True(filters.ChosenCategories.IsEmpty);
    }

    // ── choosing ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ChoosingACategory_NarrowsTheReportsToIt_AndOnlyToIt()
    {
        var filters = Loaded();

        Item(filters, Cars).IsChecked = true;

        Assert.Equal(new CategoryFilter([Cars], includeNone: false), filters.ChosenCategories);
        Assert.False(Item(filters, Fuel).IsChecked);   // the category alone does not bring its subcategories
    }

    [Fact]
    public void ChoosingASubcategory_DoesNotChooseItsCategory()
    {
        var filters = Loaded();

        Item(filters, Fuel).IsChecked = true;

        Assert.Equal(new CategoryFilter([Fuel], includeNone: false), filters.ChosenCategories);
        Assert.False(Item(filters, Cars).IsChecked);
    }

    [Fact]
    public void ChoosingNoCategory_NarrowsTheReportsToTheTransactionsWithoutOne()
    {
        var filters = Loaded();

        filters.NoCategory.IsChecked = true;

        Assert.Equal(new CategoryFilter([], includeNone: true), filters.ChosenCategories);
    }

    [Fact]
    public void ChoosingNoCategoryWithACategory_CountsBoth()
    {
        var filters = Loaded();

        filters.NoCategory.IsChecked = true;
        Item(filters, Food).IsChecked = true;

        Assert.Equal(new CategoryFilter([Food], includeNone: true), filters.ChosenCategories);
    }

    [Fact]
    public void ClearingACheckbox_TakesTheCategoryOutOfTheFilter()
    {
        var filters = Loaded();
        Item(filters, Food).IsChecked = true;

        Item(filters, Food).IsChecked = false;

        Assert.False(filters.IsActive);
        Assert.True(filters.ChosenCategories.IsEmpty);
    }

    // ── with the subcategories ──────────────────────────────────────────────────────────

    [Fact]
    public void WithSubcategories_ChoosesTheCategoryAndAllItsSubcategories()
    {
        var filters = Loaded();

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);

        Assert.Equal(new CategoryFilter([Cars, Fuel, Repairs], includeNone: false), filters.ChosenCategories);
        Assert.True(Item(filters, Cars).IsChecked);
        Assert.True(Item(filters, Fuel).IsChecked);
        Assert.True(Item(filters, Repairs).IsChecked);
    }

    [Fact]
    public void WithSubcategories_ASecondClick_ClearsThemAll()
    {
        var filters = Loaded();
        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);

        Assert.False(filters.IsActive);
        Assert.False(Item(filters, Fuel).IsChecked);
    }

    [Fact]
    public void WithSubcategories_WhenOnlyTheCategoryIsChosen_ChoosesTheRest()
    {
        var filters = Loaded();
        Item(filters, Cars).IsChecked = true;

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);

        Assert.Equal(new CategoryFilter([Cars, Fuel, Repairs], includeNone: false), filters.ChosenCategories);
    }

    [Fact]
    public void WithSubcategories_WhenOneSubcategoryIsMissing_ChoosesAll_NotClears()
    {
        var filters = Loaded();
        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);
        Item(filters, Repairs).IsChecked = false;

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);

        Assert.Equal(new CategoryFilter([Cars, Fuel, Repairs], includeNone: false), filters.ChosenCategories);
    }

    [Fact]
    public void WithSubcategories_DoesNotTouchTheOtherCategories()
    {
        var filters = Loaded();
        Item(filters, Food).IsChecked = true;

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);
        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);

        Assert.Equal(new CategoryFilter([Food], includeNone: false), filters.ChosenCategories);
    }

    [Fact]
    public void TheButton_KnowsWhetherTheCategoryIsChosenWithAllItsSubcategories()
    {
        var filters = Loaded();
        var cars    = Item(filters, Cars);
        var told    = new List<string?>();
        cars.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        Assert.False(cars.IsWithSubcategories);

        cars.SelectWithSubcategoriesCommand.Execute(null);
        Assert.True(cars.IsWithSubcategories);
        Assert.Contains(nameof(CategoryFilterItem.IsWithSubcategories), told);

        Item(filters, Fuel).IsChecked = false;
        Assert.False(cars.IsWithSubcategories);
    }

    // ── count, clear, event ─────────────────────────────────────────────────────────────

    [Fact]
    public void TheCount_IsTheNumberOfTheChosenEntries_NoCategoryIncluded()
    {
        var filters = Loaded();

        Item(filters, Cars).IsChecked = true;
        Item(filters, Food).IsChecked = true;
        filters.NoCategory.IsChecked  = true;

        Assert.Equal(3, filters.ActiveCount);
        Assert.True(filters.IsActive);
    }

    [Fact]
    public void Clear_EmptiesTheFilters()
    {
        var filters = Loaded();
        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);
        filters.NoCategory.IsChecked = true;

        filters.ClearCommand.Execute(null);

        Assert.False(filters.IsActive);
        Assert.Equal(0, filters.ActiveCount);
        Assert.True(filters.ChosenCategories.IsEmpty);
        Assert.All(filters.Categories, c => Assert.False(c.IsChecked));
        Assert.False(filters.NoCategory.IsChecked);
    }

    [Fact]
    public void Clear_IsOfferedOnlyWhileAFilterIsActive()
    {
        var filters = Loaded();

        Assert.False(filters.ClearCommand.CanExecute(null));

        Item(filters, Food).IsChecked = true;
        Assert.True(filters.ClearCommand.CanExecute(null));

        filters.ClearCommand.Execute(null);
        Assert.False(filters.ClearCommand.CanExecute(null));
    }

    [Fact]
    public void Clear_TellsWhenItBecomesAvailableAndWhenItDoesNot()
    {
        var filters = Loaded();
        var count   = 0;
        filters.ClearCommand.CanExecuteChanged += (_, _) => count++;

        Item(filters, Food).IsChecked = true;
        Assert.True(count > 0);

        count = 0;
        filters.ClearCommand.Execute(null);
        Assert.True(count > 0);
    }

    [Fact]
    public void ACategoryThatIsNotChosen_IsNotChosenWithSubcategories_EvenWhenAllTheSubcategoriesAre()
    {
        var filters = Loaded();
        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);
        Item(filters, Cars).IsChecked = false;

        Assert.False(Item(filters, Cars).IsWithSubcategories);

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);   // chooses the category again instead of clearing the rest
        Assert.Equal(new CategoryFilter([Cars, Fuel, Repairs], includeNone: false), filters.ChosenCategories);
    }

    [Fact]
    public void ACategoryWithoutSubcategories_IsNeverChosenWithSubcategories()
    {
        var filters = Loaded();

        Item(filters, Food).IsChecked = true;

        Assert.False(Item(filters, Food).IsWithSubcategories);
    }

    [Fact]
    public void WithSubcategories_ReachesTheSubcategoriesOfTheSubcategoriesToo()
    {
        var grandchild = Guid.CreateVersion7();
        var filters    = new ReportFilters();
        filters.Load([Make(Cars, "Cars"), Make(Fuel, "Fuel", Cars), Make(grandchild, "Diesel", Fuel), Make(Food, "Food")]);

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);

        Assert.Equal(2, Item(filters, grandchild).Depth);
        Assert.Equal(new CategoryFilter([Cars, Fuel, grandchild], includeNone: false), filters.ChosenCategories);
        Assert.True(Item(filters, Cars).IsWithSubcategories);
        Assert.True(Item(filters, Fuel).IsWithSubcategories);
    }

    [Fact]
    public void AChange_IsToldOnce_NotOncePerCheckbox()
    {
        var filters = Loaded();
        var count   = 0;
        filters.FiltersChanged += (_, _) => count++;

        Item(filters, Cars).SelectWithSubcategoriesCommand.Execute(null);
        Assert.Equal(1, count);

        filters.ClearCommand.Execute(null);
        Assert.Equal(2, count);
    }

    [Fact]
    public void ACheckbox_IsToldWhenItChangesWhatTheReportsCount()
    {
        var filters = Loaded();
        var count   = 0;
        filters.FiltersChanged += (_, _) => count++;

        Item(filters, Food).IsChecked = true;
        filters.NoCategory.IsChecked  = true;
        Item(filters, Food).IsChecked = false;

        Assert.Equal(3, count);
    }

    [Fact]
    public void ClearWithNothingChosen_TellsNothing()
    {
        var filters = Loaded();
        var count   = 0;
        filters.FiltersChanged += (_, _) => count++;

        filters.ClearCommand.Execute(null);

        Assert.Equal(0, count);
    }

    [Fact]
    public void TheCountAndTheActivity_AreToldWhenTheyChange()
    {
        var filters = Loaded();
        var told    = new List<string?>();
        filters.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        Item(filters, Food).IsChecked = true;

        Assert.Contains(nameof(ReportFilters.ActiveCount), told);
        Assert.Contains(nameof(ReportFilters.IsActive), told);
    }

    // ── loading again ───────────────────────────────────────────────────────────────────

    [Fact]
    public void LoadingAgain_KeepsTheChosenCategories()
    {
        var filters = Loaded();
        Item(filters, Food).IsChecked = true;
        filters.NoCategory.IsChecked  = true;
        var count = 0;
        filters.FiltersChanged += (_, _) => count++;

        filters.Load([Make(Food, "Food (renamed)"), Make(Cars, "Cars")]);

        Assert.True(Item(filters, Food).IsChecked);
        Assert.True(filters.NoCategory.IsChecked);
        Assert.Equal("Food (renamed)", Item(filters, Food).Name);
        Assert.Equal(0, count);
    }

    [Fact]
    public void ADeletedCategory_LeavesTheFilter_AndTheReportsAreTold()
    {
        var filters = Loaded();
        Item(filters, Food).IsChecked = true;
        Item(filters, Cars).IsChecked = true;
        var count = 0;
        filters.FiltersChanged += (_, _) => count++;

        filters.Load([Make(Cars, "Cars")]);

        Assert.Equal(new CategoryFilter([Cars], includeNone: false), filters.ChosenCategories);
        Assert.Equal(1, filters.ActiveCount);
        Assert.Equal(1, count);
    }

    [Fact]
    public void WhenTheLastChosenCategoryIsDeleted_NoFilterIsActive()
    {
        var filters = Loaded();
        Item(filters, Food).IsChecked = true;

        filters.Load([Make(Cars, "Cars")]);

        Assert.False(filters.IsActive);
        Assert.True(filters.ChosenCategories.IsEmpty);
    }
}
