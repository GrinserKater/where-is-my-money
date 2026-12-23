using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The filters as the user sees them in the header of a report (#87, #88, #107, #89, #111): the button, the panel with the dropdowns of the categories, the accounts, the tags and the currencies, Clear.</summary>
public class ReportFiltersViewTests
{
    private static readonly Guid Cars    = Guid.CreateVersion7();
    private static readonly Guid Fuel    = Guid.CreateVersion7();
    private static readonly Guid Food    = Guid.CreateVersion7();
    private static readonly Guid Old     = Guid.CreateVersion7();

    private sealed record Shown(Control Root, ReportFilters Filters, FakeReportAgent Agent, ReportViewModelBase Vm)
    {
        /// <summary>Everything on the screen: the page and, when they are open, the popups above it.</summary>
        public IEnumerable<Visual> Screen => TopLevel.GetTopLevel(Root) is { } top ? top.GetVisualDescendants() : Root.GetVisualDescendants();

        public T Find<T>(string name) where T : Control => Screen.OfType<T>().Single(c => c.Name == name);

        public bool Visible(string name) =>
            Screen.OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

        /// <summary>The checkboxes of the list, in the order of the list, the entry "No category" first.</summary>
        public List<CheckBox> Boxes() => Screen.OfType<CheckBox>().Where(b => b.Classes.Contains("categoryBox")).ToList();

        public CheckBox Box(string name) => Boxes().Single(b => (b.Content as string) == name);

        public List<Button> WithSubcategoriesButtons() =>
            Screen.OfType<Button>().Where(b => b.Classes.Contains("withSubcategories") && b.IsEffectivelyVisible).ToList();

        public void Click(Button button)
        {
            Assert.True(button.Command!.CanExecute(button.CommandParameter));
            button.Command.Execute(button.CommandParameter);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static ReportFilters Filters()
    {
        var filters = new ReportFilters();
        filters.Load(
        [
            new Category { Id = Cars, Name = "Cars" },
            new Category { Id = Fuel, Name = "Fuel", ParentId = Cars },
            new Category { Id = Food, Name = "Food" },
            new Category { Id = Old,  Name = "Old", IsArchived = true },
        ]);
        return filters;
    }

    /// <summary>The header of a report as far as the period and the filters go: the choice of the period with the buttons, the panel under it.</summary>
    private static Shown Show(ReportFilters? filters = null, double width = 900, double top = 0)
    {
        filters ??= Filters();
        var agent  = new FakeReportAgent();
        var vm     = new DrainByCategoryViewModel(agent, null, filters);
        var view   = new StackPanel { Spacing = 18, DataContext = vm, Margin = new Thickness(0, top, 0, 0), Children = { new ReportPeriodView(), new ReportFiltersView() } };
        var window = new Window { Content = view, Width = width, Height = 700 + top };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new Shown(view, filters, agent, vm);
    }

    private static CategoryFilterItem Item(ReportFilters filters, Guid id) => filters.Categories.Single(c => c.Id == id);

    // ── the button and the panel ────────────────────────────────────────────────────────

    [Fact]
    public Task TheButtonIsCalledFilters_AndThePanelIsClosedAtFirst() => UiTest.Run(() =>
    {
        var s = Show();

        Assert.True(s.Visible("FilterToggleButton"));
        Assert.Contains("Filters", s.Find<Button>("FilterToggleButton").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.False(s.Visible("FilterPanel"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtonOpensThePanel_AndAnotherClickClosesIt() => UiTest.Run(() =>
    {
        var s      = Show();
        var button = s.Find<Button>("FilterToggleButton");

        s.Click(button);
        Assert.True(s.Visible("FilterPanel"));

        s.Click(button);
        Assert.False(s.Visible("FilterPanel"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePanelIsOneRowOfFourDropdownButtons_CategoriesAccountsTagsAndCurrencies() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        Dispatcher.UIThread.RunJobs();

        var categories = s.Find<Button>("CategoriesDropdownButton");
        var accounts   = s.Find<Button>("AccountsDropdownButton");
        var tags       = s.Find<Button>("TagsDropdownButton");
        var currencies = s.Find<Button>("CurrenciesDropdownButton");
        Assert.Contains("Currencies", currencies.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.True(currencies.IsEffectivelyVisible);
        Assert.Contains("Categories", categories.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("Accounts",   accounts.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("Tags",       tags.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        Assert.True(categories.IsEffectivelyVisible);
        Assert.True(accounts.IsEffectivelyVisible);
        Assert.True(tags.IsEffectivelyVisible);

        var c = BoundsIn(categories, s.Root);
        var a = BoundsIn(accounts, s.Root);
        var t = BoundsIn(tags, s.Root);
        Assert.Equal(c.Top, a.Top, 1);                       // one row
        Assert.Equal(c.Top, t.Top, 1);
        var u = BoundsIn(currencies, s.Root);
        Assert.Equal(c.Top, u.Top, 1);
        Assert.True(u.Left - t.Right >= 10 - 0.5, "Currencies stands to the right of Tags, with a gap");
        Assert.True(a.Left - c.Right >= 10 - 0.5, "Accounts stands to the right of Categories, with a gap");
        Assert.True(t.Left - a.Right >= 10 - 0.5, "Tags stands to the right of Accounts, with a gap");
        var panel = s.Find<Border>("FilterPanel").Bounds;
        Assert.True(panel.Height < 80, $"the panel is one low row: {panel.Height}");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheDropdowns_AreClosedByDefault_AndNoListIsOnTheScreen() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        Dispatcher.UIThread.RunJobs();

        Assert.False(s.Find<Popup>("CategoriesPopup").IsOpen);
        Assert.False(s.Find<Popup>("AccountsPopup").IsOpen);
        Assert.False(s.Find<Popup>("TagsPopup").IsOpen);
        Assert.False(s.Find<Popup>("CurrenciesPopup").IsOpen);
        Assert.Empty(s.Boxes());
        Assert.False(s.Visible("CategorySearchBox"));
        Assert.False(s.Visible("AccountSearchBox"));
        Assert.False(s.Visible("TagSearchBox"));
        Assert.False(s.Visible("CurrencySearchBox"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtonOfADropdown_OpensItsPopup_AndAnotherClickClosesIt() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        Dispatcher.UIThread.RunJobs();
        var categories = s.Find<Button>("CategoriesDropdownButton");
        var accounts   = s.Find<Button>("AccountsDropdownButton");

        s.Click(categories);
        Assert.True(s.Find<Popup>("CategoriesPopup").IsOpen);
        Assert.False(s.Find<Popup>("AccountsPopup").IsOpen);
        Assert.True(s.Visible("CategorySearchBox"));
        Assert.NotEmpty(s.Boxes());

        s.Click(categories);
        Assert.False(s.Find<Popup>("CategoriesPopup").IsOpen);
        Assert.Empty(s.Boxes());

        s.Click(accounts);
        Assert.True(s.Find<Popup>("AccountsPopup").IsOpen);
        Assert.False(s.Find<Popup>("CategoriesPopup").IsOpen);
        Assert.True(s.Visible("AccountSearchBox"));

        s.Click(accounts);
        s.Click(s.Find<Button>("TagsDropdownButton"));
        Assert.True(s.Find<Popup>("TagsPopup").IsOpen);
        Assert.False(s.Find<Popup>("AccountsPopup").IsOpen);
        Assert.True(s.Visible("TagSearchBox"));

        s.Click(s.Find<Button>("TagsDropdownButton"));
        s.Click(s.Find<Button>("CurrenciesDropdownButton"));
        Assert.True(s.Find<Popup>("CurrenciesPopup").IsOpen);
        Assert.False(s.Find<Popup>("TagsPopup").IsOpen);
        Assert.True(s.Visible("CurrencySearchBox"));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("Categories")]
    [InlineData("Accounts")]
    [InlineData("Tags")]
    [InlineData("Currencies")]
    public Task ThePopup_StandsUnderItsButton_FromItsLeftEdge_WithASmallGap(string which) => UiTest.Run(() =>
    {
        var filters = Filters();
        filters.LoadAccounts([new AccountChoice(Main, "Main", "EUR")]);
        filters.LoadTags([new Tag { Id = Holiday, Name = "holiday" }]);
        filters.LoadCurrencies([new CurrencyChoice("EUR", "Euro")]);
        filters.IsPanelOpen = true;
        var s = Show(filters, top: 400);   // room above the buttons too: a popup that is put on top would show
        s.Click(s.Find<Button>($"{which}DropdownButton"));

        var popup  = s.Find<Popup>($"{which}Popup");
        var button = BoundsIn(s.Find<Button>($"{which}DropdownButton"), s.Root);
        var shown  = BoundsIn((Control)popup.Child!, s.Root);

        Assert.True(popup.IsOpen);
        Assert.Equal(button.Left, shown.Left, 1);
        Assert.Equal(button.Bottom + 6, shown.Top, 1);
        return Task.CompletedTask;
    });

    [Fact]
    public Task APopup_IsClosedByAClickOutsideIt() => UiTest.Run(() =>
    {
        var s = Show();

        Assert.True(s.Find<Popup>("CategoriesPopup").IsLightDismissEnabled);
        Assert.True(s.Find<Popup>("AccountsPopup").IsLightDismissEnabled);
        Assert.True(s.Find<Popup>("TagsPopup").IsLightDismissEnabled);
        Assert.True(s.Find<Popup>("CurrenciesPopup").IsLightDismissEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task APopupThatIsDismissed_ClosesInTheModel_AndForgetsItsSearch() => UiTest.Run(() =>
    {
        var s = ShowOpen();
        Type(s, "fuel");

        s.Find<Popup>("CategoriesPopup").IsOpen = false;   // what the light dismiss does
        Dispatcher.UIThread.RunJobs();

        Assert.False(s.Filters.IsCategoriesOpen);
        Assert.Equal("", s.Filters.SearchText);
        return Task.CompletedTask;
    });

    [Fact]
    public Task APopupOfTheAccountsThatIsDismissed_ClosesInTheModel_AndForgetsItsSearch() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        TypeAccount(s, "cash");

        s.Find<Popup>("AccountsPopup").IsOpen = false;   // what the light dismiss does
        Dispatcher.UIThread.RunJobs();

        Assert.False(s.Filters.IsAccountsOpen);
        Assert.Equal("", s.Filters.AccountSearchText);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ChoosingInAPopup_LeavesItOpen() => UiTest.Run(() =>
    {
        var s = ShowOpen();

        s.Box("Food").IsChecked = true;
        s.Box("Old").IsChecked  = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(s.Filters.IsCategoriesOpen);
        Assert.True(s.Find<Popup>("CategoriesPopup").IsOpen);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingThePanel_ClosesThePopupsToo() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        Assert.True(s.Find<Popup>("AccountsPopup").IsOpen);
        s.Filters.IsTagsOpen = true;
        s.Filters.IsCurrenciesOpen = true;
        Dispatcher.UIThread.RunJobs();

        s.Click(s.Find<Button>("FilterToggleButton"));

        Assert.False(s.Find<Popup>("CategoriesPopup").IsOpen);
        Assert.False(s.Find<Popup>("AccountsPopup").IsOpen);
        Assert.False(s.Find<Popup>("TagsPopup").IsOpen);
        Assert.False(s.Find<Popup>("CurrenciesPopup").IsOpen);
        Assert.Empty(s.Boxes());
        return Task.CompletedTask;
    });

    [Fact]
    public Task AVeryLongListOfCategories_ScrollsInsteadOfGrowing() => UiTest.Run(() =>
    {
        var filters = new ReportFilters();
        filters.Load(Enumerable.Range(0, 60).Select(i => new Category { Id = Guid.CreateVersion7(), Name = $"Category {i:00}" }).ToList());
        filters.IsPanelOpen = true;
        filters.IsCategoriesOpen = true;
        var s = Show(filters);
        Dispatcher.UIThread.RunJobs();

        var scroll = s.Find<ItemsControl>("CategoriesList").FindAncestorOfType<ScrollViewer>()!;

        Assert.True(scroll.Bounds.Height <= 300 + 0.5, $"the list of the categories should scroll: {scroll.Bounds.Height}");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        return Task.CompletedTask;
    });

    // ── the numbers on the dropdown buttons ─────────────────────────────────────────────

    [Fact]
    public Task TheButtons_ShowHowManyAreChosenInTheirList_AndNothingWhenNone() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        Assert.False(s.Visible("CategoriesBadge"));
        Assert.False(s.Visible("AccountsBadge"));

        Item(s.Filters, Food).IsChecked = true;
        s.Filters.NoCategory.IsChecked  = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(s.Visible("CategoriesBadge"));
        Assert.Equal("2", s.Find<Border>("CategoriesBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.False(s.Visible("AccountsBadge"));

        AccountBox(s, "Cash").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(s.Visible("AccountsBadge"));
        Assert.Equal("1", s.Find<Border>("AccountsBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal("2", s.Find<Border>("CategoriesBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal("3", s.Find<Border>("FilterBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);

        s.Click(s.Find<Button>("ClearFiltersButton"));
        Assert.False(s.Visible("CategoriesBadge"));
        Assert.False(s.Visible("AccountsBadge"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheNumbersStayOnTheButtons_EvenWhenThePopupsAreClosed() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        Item(s.Filters, Food).IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.False(s.Find<Popup>("CategoriesPopup").IsOpen);
        Assert.Equal("1", s.Find<Border>("CategoriesBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        return Task.CompletedTask;
    });

    // ── where the buttons stand ─────────────────────────────────────────────────────────

    private static Rect BoundsIn(Control control, Visual root) => new(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    [Fact]
    public Task TheButtonsStandInTheHeaderOfThePeriod_NotInThePanelView() => UiTest.Run(() =>
    {
        var s = Show();

        var period = Assert.Single(s.Root.GetVisualDescendants().OfType<ReportPeriodView>());
        Assert.Single(period.GetVisualDescendants().OfType<ReportFilterButtons>());
        var panel = Assert.Single(s.Root.GetVisualDescendants().OfType<ReportFiltersView>());
        Assert.Empty(panel.GetVisualDescendants().OfType<ReportFilterButtons>());
        Assert.DoesNotContain(panel.GetVisualDescendants().OfType<Button>(), b => b.Name is "FilterToggleButton" or "ClearFiltersButton");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheFiltersButton_StandsAtTheRightEndOfTheRowOfTheChips() => UiTest.Run(() =>
    {
        var s     = Show();
        var chips = s.Root.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("periodChip")).ToList();
        var first = BoundsIn(chips.First(), s.Root);
        var last  = BoundsIn(chips.Last(), s.Root);
        var filters = BoundsIn(s.Find<Button>("FilterToggleButton"), s.Root);

        Assert.True(filters.Left > last.Right, "to the right of the last chip");
        Assert.True(filters.Top < first.Bottom && filters.Bottom > first.Top, "in the row of the chips");
        Assert.Equal(s.Root.Bounds.Width, filters.Right, 1);   // at the right end of the header
        return Task.CompletedTask;
    });

    [Fact]
    public Task Clear_StandsLeftOfFilters_AndFiltersStaysWhereItIsWhenClearAppears() => UiTest.Run(() =>
    {
        var s = Show();
        var before = BoundsIn(s.Find<Button>("FilterToggleButton"), s.Root);

        Item(s.Filters, Food).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var after = BoundsIn(s.Find<Button>("FilterToggleButton"), s.Root);
        var clear = BoundsIn(s.Find<Button>("ClearFiltersButton"), s.Root);

        Assert.True(clear.Right <= after.Left, "Clear is to the left of Filters");
        Assert.Equal(before.Right, after.Right, 1);   // Filters does not move
        Assert.Equal(before.Top, after.Top, 1);
        Assert.True(clear.Left > BoundsIn(s.Root.GetVisualDescendants().OfType<Button>().Last(b => b.Classes.Contains("periodChip")), s.Root).Right,
            "there is room for Clear beside the chips");
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenTheChipsWrap_TheButtonsStayAtTheRightInTheFirstRow() => UiTest.Run(() =>
    {
        var s = Show(width: 520);
        Item(s.Filters, Food).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        var chips   = s.Root.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("periodChip")).ToList();
        var filters = BoundsIn(s.Find<Button>("FilterToggleButton"), s.Root);
        var clear   = BoundsIn(s.Find<Button>("ClearFiltersButton"), s.Root);

        Assert.True(chips.Select(c => BoundsIn(c, s.Root).Top).Distinct().Count() > 1, "the chips wrap in this width");
        Assert.True(filters.Right <= s.Root.Bounds.Width + 0.5);
        Assert.True(clear.Right <= filters.Left);
        Assert.True(filters.Top < BoundsIn(chips.First(), s.Root).Bottom, "in the first row");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtonsKeepADistanceFromTheChips() => UiTest.Run(() =>
    {
        var s       = Show(width: 520);
        var chips   = s.Root.GetVisualDescendants().OfType<WrapPanel>().First();
        var buttons = Assert.Single(s.Root.GetVisualDescendants().OfType<ReportFilterButtons>());

        Assert.True(BoundsIn(buttons, s.Root).Left - BoundsIn(chips, s.Root).Right >= 12 - 0.5,
            "the chips and the buttons must not touch");
        return Task.CompletedTask;
    });

    // ── the badge and Clear ─────────────────────────────────────────────────────────────

    [Fact]
    public Task WithNothingChosen_NeitherTheBadgeNorClearIsShown() => UiTest.Run(() =>
    {
        var s = Show();

        Assert.False(s.Visible("FilterBadge"));
        Assert.False(s.Visible("ClearFiltersButton"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WithAFilter_TheBadgeShowsHowManyAreChosen_AndClearIsShown() => UiTest.Run(() =>
    {
        var s = Show();

        Item(s.Filters, Food).IsChecked = true;
        s.Filters.NoCategory.IsChecked  = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(s.Visible("FilterBadge"));
        Assert.Equal("2", s.Find<Border>("FilterBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.True(s.Visible("ClearFiltersButton"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Clear_EmptiesTheFilters_AndHidesTheBadgeAndItself() => UiTest.Run(() =>
    {
        var s = Show();
        Item(s.Filters, Food).IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        s.Click(s.Find<Button>("ClearFiltersButton"));

        Assert.False(s.Filters.IsActive);
        Assert.False(s.Visible("FilterBadge"));
        Assert.False(s.Visible("ClearFiltersButton"));
        return Task.CompletedTask;
    });

    // ── the list ────────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheListStartsWithNoCategory_ThenTheCategoriesWithTheirSubcategories() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["No category", "Cars", "Fuel", "Food", "Old"], s.Boxes().Select(b => (string)b.Content!).ToArray());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSubcategoryIsIndentedUnderItsCategory() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        var cars = s.Box("Cars").TranslatePoint(default, s.Root)!.Value.X;
        var fuel = s.Box("Fuel").TranslatePoint(default, s.Root)!.Value.X;
        var food = s.Box("Food").TranslatePoint(default, s.Root)!.Value.X;

        Assert.True(fuel > cars + 10, $"the subcategory should be indented: {cars} vs {fuel}");
        Assert.Equal(cars, food, 1);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnArchivedCategoryHasTheMark_TheOthersDoNot() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        var marks = s.Screen.OfType<TextBlock>().Where(t => t.Classes.Contains("archivedMark") && t.IsEffectivelyVisible).ToList();

        var mark = Assert.Single(marks);
        Assert.Equal("archived", mark.Text);
        // the mark stands in the row of "Old"
        var row = s.Box("Old").FindAncestorOfType<Grid>()!;
        Assert.Contains(mark, row.GetVisualDescendants());
        return Task.CompletedTask;
    });

    // ── the search ──────────────────────────────────────────────────────────────────────

    private static string[] VisibleNames(Shown s) =>
        s.Boxes().Where(b => b.IsEffectivelyVisible).Select(b => (string)b.Content!).ToArray();

    private static Shown ShowOpen()
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();
        return s;
    }

    private static void Type(Shown s, string text)
    {
        s.Find<TextBox>("CategorySearchBox").Text = text;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task ThePopupHasASearchFieldAboveTheList_WithoutAHintText() => UiTest.Run(() =>
    {
        var s   = ShowOpen();
        var box = s.Find<TextBox>("CategorySearchBox");

        Assert.True(box.IsEffectivelyVisible);
        Assert.True(string.IsNullOrEmpty(box.PlaceholderText));
        Assert.True(string.IsNullOrEmpty(box.Text));
        Assert.True(BoundsIn(box, s.Root).Bottom <= BoundsIn(s.Boxes().First(), s.Root).Top, "above the first entry");
        Assert.True(BoundsIn(box, s.Root).Top >= BoundsIn(s.Find<Button>("CategoriesDropdownButton"), s.Root).Bottom, "under the button of the dropdown");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSearchField_IsOnlyThereWhenThePopupIsOpen() => UiTest.Run(() =>
    {
        var s = Show();

        Assert.False(s.Visible("CategorySearchBox"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTypedText_NarrowsTheList() => UiTest.Run(() =>
    {
        var s = ShowOpen();

        Type(s, "oo");

        Assert.Equal(["Food"], VisibleNames(s));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACategoryThatMatches_IsShownWithItsSubcategories_AndASubcategoryWithItsCategory() => UiTest.Run(() =>
    {
        var s = ShowOpen();

        Type(s, "cars");
        Assert.Equal(["Cars", "Fuel"], VisibleNames(s));

        Type(s, "fuel");
        Assert.Equal(["Cars", "Fuel"], VisibleNames(s));
        return Task.CompletedTask;
    });

    [Fact]
    public Task NoCategory_TakesPartInTheSearch() => UiTest.Run(() =>
    {
        var s = ShowOpen();

        Type(s, "no cat");

        Assert.Equal(["No category"], VisibleNames(s));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnEmptyField_ShowsEverythingAgain() => UiTest.Run(() =>
    {
        var s = ShowOpen();
        Type(s, "oo");

        Type(s, "");

        Assert.Equal(["No category", "Cars", "Fuel", "Food", "Old"], VisibleNames(s));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenNothingMatches_TheListSaysSo_AndOtherwiseDoesNot() => UiTest.Run(() =>
    {
        var s = ShowOpen();
        Assert.False(s.Visible("NoCategoriesText"));

        Type(s, "zzz");
        Assert.True(s.Visible("NoCategoriesText"));
        Assert.Equal("No categories match.", s.Find<TextBlock>("NoCategoriesText").Text);
        Assert.Empty(VisibleNames(s));

        Type(s, "food");
        Assert.False(s.Visible("NoCategoriesText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AHiddenChosenCategory_StaysChosen_AndCounted() => UiTest.Run(() =>
    {
        var s = ShowOpen();
        s.Box("Food").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Type(s, "cars");
        Assert.DoesNotContain("Food", VisibleNames(s));
        Assert.Equal("1", s.Find<Border>("FilterBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.True(s.Visible("ClearFiltersButton"));

        Type(s, "");
        Assert.True(s.Box("Food").IsChecked);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingThePanel_ClearsTheField_AndTheListIsWholeWhenThePopupOpensAgain() => UiTest.Run(() =>
    {
        var s = ShowOpen();
        Type(s, "fuel");

        s.Click(s.Find<Button>("FilterToggleButton"));   // closes
        s.Click(s.Find<Button>("FilterToggleButton"));   // opens
        s.Click(s.Find<Button>("CategoriesDropdownButton"));

        Assert.Equal("", s.Find<TextBox>("CategorySearchBox").Text ?? "");
        Assert.Equal(["No category", "Cars", "Fuel", "Food", "Old"], VisibleNames(s));
        return Task.CompletedTask;
    });

    // ── the accounts (#88) ──────────────────────────────────────────────────────────────

    private static readonly Guid Main    = Guid.CreateVersion7();
    private static readonly Guid Cash    = Guid.CreateVersion7();
    private static readonly Guid Savings = Guid.CreateVersion7();
    private static readonly Guid OldAcc  = Guid.CreateVersion7();

    private static Shown ShowWithAccounts(int extra = 0)
    {
        var filters = Filters();
        var accounts = new List<AccountChoice>
        {
            new(Main,    "Main",    "EUR"),
            new(Cash,    "Cash",    "CHF"),
            new(Savings, "Savings", "EUR", IsHidden: true),
            new(OldAcc,  "Old",     "EUR", IsArchived: true),
        };
        for (var i = 0; i < extra; i++)
            accounts.Add(new AccountChoice(Guid.CreateVersion7(), $"Extra {i}", "USD"));
        filters.LoadAccounts(accounts);
        filters.IsPanelOpen = true;
        filters.IsCategoriesOpen = true;
        filters.IsAccountsOpen = true;
        var s = Show(filters);
        Dispatcher.UIThread.RunJobs();
        return s;
    }

    private static List<CheckBox> AccountBoxes(Shown s) =>
        s.Screen.OfType<CheckBox>().Where(b => b.Classes.Contains("accountBox")).ToList();

    private static CheckBox AccountBox(Shown s, string name) => AccountBoxes(s).Single(b => (b.Content as string) == name);

    private static Grid RowOf(Control box) => box.FindAncestorOfType<Grid>()!;

    [Fact]
    public Task ThePopupOfTheAccounts_StandsUnderItsButton_WithTheSearchFieldAboveTheList() => UiTest.Run(() =>
    {
        var s   = ShowWithAccounts();
        var box = s.Find<TextBox>("AccountSearchBox");

        Assert.True(BoundsIn(box, s.Root).Top >= BoundsIn(s.Find<Button>("AccountsDropdownButton"), s.Root).Bottom, "under the button of the dropdown");
        Assert.True(BoundsIn(box, s.Root).Bottom <= BoundsIn(AccountBoxes(s).First(), s.Root).Top, "above the first account");
        Assert.True(string.IsNullOrEmpty(box.PlaceholderText));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheAccountsAreListedInTheGivenOrder_EachWithACheckbox() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        Assert.Equal(["Main", "Cash", "Savings", "Old"], AccountBoxes(s).Select(b => (string)b.Content!).ToArray());
        Assert.All(AccountBoxes(s), b => Assert.True(b.IsEffectivelyVisible));
        Assert.All(AccountBoxes(s), b => Assert.False(b.IsChecked));
        return Task.CompletedTask;
    });

    [Fact]
    public Task EveryAccountShowsItsCurrencyCode() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        string CodeOf(string name) => RowOf(AccountBox(s, name)).GetVisualDescendants().OfType<TextBlock>()
            .Single(t => t.Classes.Contains("accountCurrency")).Text!;

        Assert.Equal("EUR", CodeOf("Main"));
        Assert.Equal("CHF", CodeOf("Cash"));
        Assert.Equal("EUR", CodeOf("Savings"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AHiddenAndAnArchivedAccountHaveTheirMarks_TheOthersDoNot() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        string[] MarksOf(string name) => RowOf(AccountBox(s, name)).GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("accountMark") && t.IsEffectivelyVisible).Select(t => t.Text!).ToArray();

        Assert.Empty(MarksOf("Main"));
        Assert.Empty(MarksOf("Cash"));
        Assert.Equal(["hidden"], MarksOf("Savings"));
        Assert.Equal(["archived"], MarksOf("Old"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACheckbox_ChoosesTheAccount_AndTheBadgeAndClearShowIt() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        AccountBox(s, "Cash").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new AccountFilter([Cash]), s.Filters.ChosenAccounts);
        Assert.Equal("1", s.Find<Border>("FilterBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.True(s.Visible("ClearFiltersButton"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task SeveralAccounts_AreChosenTogether_HiddenAndArchivedOnesToo() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        AccountBox(s, "Main").IsChecked    = true;
        AccountBox(s, "Savings").IsChecked = true;
        AccountBox(s, "Old").IsChecked     = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new AccountFilter([Main, Savings, OldAcc]), s.Filters.ChosenAccounts);
        Assert.Equal("3", s.Find<Border>("FilterBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Clear_UnchecksTheAccountsToo() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        AccountBox(s, "Main").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        s.Click(s.Find<Button>("ClearFiltersButton"));

        Assert.All(AccountBoxes(s), b => Assert.False(b.IsChecked));
        Assert.True(s.Filters.ChosenAccounts.IsEmpty);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCheckboxes_FollowTheAccountsThatAreChosenElsewhere() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        s.Filters.Accounts.Single(a => a.Id == Cash).IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(AccountBox(s, "Cash").IsChecked);
        Assert.False(AccountBox(s, "Main").IsChecked);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSearchOfTheCategories_LeavesTheAccountsAlone() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        Type(s, "zzz");

        Assert.Equal(4, AccountBoxes(s).Count(b => b.IsEffectivelyVisible));
        Assert.True(s.Visible("NoCategoriesText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheAccountsAreGoneWithThePanel() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        Assert.Equal(4, AccountBoxes(s).Count(b => b.IsEffectivelyVisible));

        s.Filters.IsPanelOpen = false;
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(AccountBoxes(s));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AVeryLongListOfAccounts_ScrollsInsteadOfGrowing() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts(extra: 40);

        var list = s.Find<ItemsControl>("AccountsList");
        var scroll = list.FindAncestorOfType<ScrollViewer>()!;

        Assert.True(scroll.Bounds.Height <= 260 + 0.5, $"the list of the accounts should scroll: {scroll.Bounds.Height}");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        return Task.CompletedTask;
    });

    private static void TypeAccount(Shown s, string text)
    {
        s.Find<TextBox>("AccountSearchBox").Text = text;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task TheTypedText_NarrowsTheListOfTheAccounts() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        TypeAccount(s, "sav");

        Assert.Equal(["Savings"], AccountBoxes(s).Where(b => b.IsEffectivelyVisible).Select(b => (string)b.Content!).ToArray());
        Assert.False(s.Visible("NoAccountsText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenNoAccountMatches_TheListSaysSo_AndOtherwiseDoesNot() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        Assert.False(s.Visible("NoAccountsText"));

        TypeAccount(s, "zzz");
        Assert.True(s.Visible("NoAccountsText"));
        Assert.Equal("No accounts match.", s.Find<TextBlock>("NoAccountsText").Text);
        Assert.DoesNotContain(AccountBoxes(s), b => b.IsEffectivelyVisible);

        TypeAccount(s, "main");
        Assert.False(s.Visible("NoAccountsText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnAccountThatIsHiddenBySearch_StaysChosen_AndCounted() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        AccountBox(s, "Savings").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        TypeAccount(s, "cash");

        Assert.DoesNotContain("Savings", AccountBoxes(s).Where(b => b.IsEffectivelyVisible).Select(b => (string)b.Content!));
        Assert.Equal("1", s.Find<Border>("AccountsBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal(new AccountFilter([Savings]), s.Filters.ChosenAccounts);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingThePopupOfTheAccounts_ClearsItsField_AndTheListIsWholeWhenItOpensAgain() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        TypeAccount(s, "cash");

        s.Click(s.Find<Button>("AccountsDropdownButton"));   // closes
        s.Click(s.Find<Button>("AccountsDropdownButton"));   // opens

        Assert.Equal("", s.Find<TextBox>("AccountSearchBox").Text ?? "");
        Assert.Equal(4, AccountBoxes(s).Count(b => b.IsEffectivelyVisible));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSearchOfTheAccounts_LeavesTheCategoriesAlone() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();

        TypeAccount(s, "zzz");

        Assert.Equal(["No category", "Cars", "Fuel", "Food", "Old"], VisibleNames(s));
        Assert.False(s.Visible("NoCategoriesText"));
        return Task.CompletedTask;
    });

    // ── the tags (#89) ──────────────────────────────────────────────────────────────────

    private static readonly Guid Holiday = Guid.CreateVersion7();
    private static readonly Guid Work    = Guid.CreateVersion7();
    private static readonly Guid Gift    = Guid.CreateVersion7();

    private static Shown ShowWithTags(int extra = 0)
    {
        var filters = Filters();
        var tags = new List<Tag>
        {
            new() { Id = Work,    Name = "work" },
            new() { Id = Holiday, Name = "holiday" },
            new() { Id = Gift,    Name = "gift", IsArchived = true },
        };
        for (var i = 0; i < extra; i++)
            tags.Add(new Tag { Id = Guid.CreateVersion7(), Name = $"extra {i:00}" });
        filters.LoadTags(tags);
        filters.IsPanelOpen = true;
        filters.IsTagsOpen = true;
        var s = Show(filters);
        Dispatcher.UIThread.RunJobs();
        return s;
    }

    private static List<CheckBox> TagBoxes(Shown s) =>
        s.Screen.OfType<CheckBox>().Where(b => b.Classes.Contains("tagBox")).ToList();

    private static CheckBox TagBox(Shown s, string name) => TagBoxes(s).Single(b => (b.Content as string) == name);

    private static string[] VisibleTags(Shown s) =>
        TagBoxes(s).Where(b => b.IsEffectivelyVisible).Select(b => (string)b.Content!).ToArray();

    private static void TypeTag(Shown s, string text)
    {
        s.Find<TextBox>("TagSearchBox").Text = text;
        Dispatcher.UIThread.RunJobs();
    }

    private static string[] ChipTexts(Shown s) =>
        s.Find<Panel>("TagMatchChips").GetVisualDescendants().OfType<Button>().Select(b => (string)b.Content!).ToArray();

    [Fact]
    public Task ThePopupOfTheTags_HasTheSearchField_TheChips_AndTheListOfTheTagsInThatOrder() => UiTest.Run(() =>
    {
        var s     = ShowWithTags();
        var chips = BoundsIn(s.Find<Panel>("TagMatchChips"), s.Root);
        var box   = BoundsIn(s.Find<TextBox>("TagSearchBox"), s.Root);
        var first = BoundsIn(TagBoxes(s).First(), s.Root);
        var button = BoundsIn(s.Find<Button>("TagsDropdownButton"), s.Root);

        Assert.True(chips.Top >= button.Bottom, "the chips are in the popup, under the button");
        Assert.True(chips.Bottom <= box.Top, "the chips are above the search field");
        Assert.True(box.Bottom <= first.Top, "the search field is above the list");
        Assert.True(string.IsNullOrEmpty(s.Find<TextBox>("TagSearchBox").PlaceholderText));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTagsAreListedByName_EachWithACheckbox() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        Assert.Equal(["gift", "holiday", "work"], TagBoxes(s).Select(b => (string)b.Content!).ToArray());
        Assert.All(TagBoxes(s), b => Assert.True(b.IsEffectivelyVisible));
        Assert.All(TagBoxes(s), b => Assert.False(b.IsChecked));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnArchivedTagHasTheMark_TheOthersDoNot() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        string[] MarksOf(string name) => RowOf(TagBox(s, name)).GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("tagMark") && t.IsEffectivelyVisible).Select(t => t.Text!).ToArray();

        Assert.Equal(["archived"], MarksOf("gift"));
        Assert.Empty(MarksOf("holiday"));
        Assert.Empty(MarksOf("work"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACheckbox_ChoosesTheTag_AndTheButtonsShowIt() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        TagBox(s, "holiday").IsChecked = true;
        TagBox(s, "gift").IsChecked    = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new TagFilter([Holiday, Gift]), s.Filters.ChosenTags);
        Assert.Equal("2", s.Find<Border>("TagsBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal("2", s.Find<Border>("FilterBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.True(s.Visible("ClearFiltersButton"));
        Assert.True(s.Filters.IsTagsOpen, "choosing leaves the popup open");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheBadgeOfTheTags_IsShownOnlyWhenTagsAreChosen_EvenWhenThePopupIsClosed() => UiTest.Run(() =>
    {
        var s = ShowWithTags();
        Assert.False(s.Visible("TagsBadge"));

        TagBox(s, "work").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        s.Filters.IsTagsOpen = false;
        Dispatcher.UIThread.RunJobs();

        Assert.True(s.Visible("TagsBadge"));
        Assert.Equal("1", s.Find<Border>("TagsBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.False(s.Visible("CategoriesBadge"));
        Assert.False(s.Visible("AccountsBadge"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Clear_UnchecksTheTags_AndSetsTheChipBackToAny() => UiTest.Run(() =>
    {
        var s = ShowWithTags();
        TagBox(s, "work").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        s.Click(s.Find<Button>("MatchAllButton"));

        s.Click(s.Find<Button>("ClearFiltersButton"));

        Assert.All(TagBoxes(s), b => Assert.False(b.IsChecked));
        Assert.True(s.Filters.ChosenTags.IsEmpty);
        Assert.Equal(TagMatch.Any, s.Filters.TagsMatch);
        Assert.Contains("selected", s.Find<Button>("MatchAnyButton").Classes);
        Assert.DoesNotContain("selected", s.Find<Button>("MatchAllButton").Classes);
        Assert.False(s.Visible("TagsBadge"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCheckboxes_FollowTheTagsThatAreChosenElsewhere() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        s.Filters.Tags.Single(t => t.Id == Work).IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(TagBox(s, "work").IsChecked);
        Assert.False(TagBox(s, "holiday").IsChecked);
        return Task.CompletedTask;
    });

    // ── any or all of the tags ──────────────────────────────────────────────────────────

    [Fact]
    public Task TheChips_AreCalledAnyOfTheTags_AndAllOfTheTags_AndAnyIsChosenAtFirst() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        Assert.Equal(["Any of the tags", "All of the tags"], ChipTexts(s));
        Assert.Contains("selected", s.Find<Button>("MatchAnyButton").Classes);
        Assert.DoesNotContain("selected", s.Find<Button>("MatchAllButton").Classes);
        Assert.True(BoundsIn(s.Find<Button>("MatchAnyButton"), s.Root).Right <= BoundsIn(s.Find<Button>("MatchAllButton"), s.Root).Left,
            "Any stands before All");
        return Task.CompletedTask;
    });

    [Fact]
    public Task AChip_ChoosesTheMatch_AndShowsWhichOneIsChosen() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        s.Click(s.Find<Button>("MatchAllButton"));
        Assert.Equal(TagMatch.All, s.Filters.TagsMatch);
        Assert.Contains("selected", s.Find<Button>("MatchAllButton").Classes);
        Assert.DoesNotContain("selected", s.Find<Button>("MatchAnyButton").Classes);

        s.Click(s.Find<Button>("MatchAnyButton"));
        Assert.Equal(TagMatch.Any, s.Filters.TagsMatch);
        Assert.Contains("selected", s.Find<Button>("MatchAnyButton").Classes);
        Assert.DoesNotContain("selected", s.Find<Button>("MatchAllButton").Classes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheChips_FollowTheMatchThatIsSetElsewhere() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        s.Filters.TagsMatch = TagMatch.All;
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("selected", s.Find<Button>("MatchAllButton").Classes);
        Assert.DoesNotContain("selected", s.Find<Button>("MatchAnyButton").Classes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheMatch_IsNotCountedOnTheButtons() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        s.Click(s.Find<Button>("MatchAllButton"));

        Assert.False(s.Visible("TagsBadge"));
        Assert.False(s.Visible("FilterBadge"));
        Assert.False(s.Visible("ClearFiltersButton"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheChosenMatch_StaysWhenThePopupIsClosedAndOpenedAgain() => UiTest.Run(() =>
    {
        var s = ShowWithTags();
        s.Click(s.Find<Button>("MatchAllButton"));

        s.Click(s.Find<Button>("TagsDropdownButton"));   // closes
        s.Click(s.Find<Button>("TagsDropdownButton"));   // opens

        Assert.Contains("selected", s.Find<Button>("MatchAllButton").Classes);
        return Task.CompletedTask;
    });

    // ── the search of the tags ──────────────────────────────────────────────────────────

    [Fact]
    public Task TheTypedText_NarrowsTheListOfTheTags() => UiTest.Run(() =>
    {
        var s = ShowWithTags();

        TypeTag(s, "ol");

        Assert.Equal(["holiday"], VisibleTags(s));
        Assert.False(s.Visible("NoTagsText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenNoTagMatches_TheListSaysSo_AndOtherwiseDoesNot() => UiTest.Run(() =>
    {
        var s = ShowWithTags();
        Assert.False(s.Visible("NoTagsText"));

        TypeTag(s, "zzz");
        Assert.True(s.Visible("NoTagsText"));
        Assert.Equal("No tags match.", s.Find<TextBlock>("NoTagsText").Text);
        Assert.Empty(VisibleTags(s));

        TypeTag(s, "work");
        Assert.False(s.Visible("NoTagsText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ATagThatIsHiddenBySearch_StaysChosen_AndCounted() => UiTest.Run(() =>
    {
        var s = ShowWithTags();
        TagBox(s, "work").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        TypeTag(s, "holiday");

        Assert.DoesNotContain("work", VisibleTags(s));
        Assert.Equal("1", s.Find<Border>("TagsBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal(new TagFilter([Work]), s.Filters.ChosenTags);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingThePopupOfTheTags_ClearsItsField_AndTheListIsWholeWhenItOpensAgain() => UiTest.Run(() =>
    {
        var s = ShowWithTags();
        TypeTag(s, "work");

        s.Click(s.Find<Button>("TagsDropdownButton"));   // closes
        s.Click(s.Find<Button>("TagsDropdownButton"));   // opens

        Assert.Equal("", s.Find<TextBox>("TagSearchBox").Text ?? "");
        Assert.Equal(3, VisibleTags(s).Length);
        return Task.CompletedTask;
    });

    [Fact]
    public Task APopupOfTheTagsThatIsDismissed_ClosesInTheModel_AndForgetsItsSearch() => UiTest.Run(() =>
    {
        var s = ShowWithTags();
        TypeTag(s, "work");

        s.Find<Popup>("TagsPopup").IsOpen = false;   // what the light dismiss does
        Dispatcher.UIThread.RunJobs();

        Assert.False(s.Filters.IsTagsOpen);
        Assert.Equal("", s.Filters.TagSearchText);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSearchOfTheTags_LeavesTheCategoriesAndTheAccountsAlone() => UiTest.Run(() =>
    {
        var s = ShowWithTags();
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        TypeTag(s, "zzz");

        Assert.Equal(["No category", "Cars", "Fuel", "Food", "Old"], VisibleNames(s));
        Assert.False(s.Visible("NoCategoriesText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AVeryLongListOfTags_ScrollsInsteadOfGrowing() => UiTest.Run(() =>
    {
        var s = ShowWithTags(extra: 40);

        var scroll = s.Find<ItemsControl>("TagsList").FindAncestorOfType<ScrollViewer>()!;

        Assert.True(scroll.Bounds.Height <= 260 + 0.5, $"the list of the tags should scroll: {scroll.Bounds.Height}");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        return Task.CompletedTask;
    });

    // ── the currencies (#111) ───────────────────────────────────────────────────────────

    private static Shown ShowWithCurrencies(int extra = 0)
    {
        var filters = Filters();
        var currencies = new List<CurrencyChoice>
        {
            new("PLN", "Zloty"),
            new("EUR", "Euro"),
            new("CHF", "Swiss Franc"),
        };
        for (var i = 0; i < extra; i++)
            currencies.Add(new CurrencyChoice($"X{i:00}", $"Extra {i:00}"));
        filters.LoadCurrencies(currencies);
        filters.IsPanelOpen = true;
        filters.IsCurrenciesOpen = true;
        var s = Show(filters);
        Dispatcher.UIThread.RunJobs();
        return s;
    }

    private static List<CheckBox> CurrencyBoxes(Shown s) =>
        s.Screen.OfType<CheckBox>().Where(b => b.Classes.Contains("currencyBox")).ToList();

    private static CheckBox CurrencyBox(Shown s, string display) => CurrencyBoxes(s).Single(b => (b.Content as string) == display);

    private static string[] VisibleCurrencies(Shown s) =>
        CurrencyBoxes(s).Where(b => b.IsEffectivelyVisible).Select(b => (string)b.Content!).ToArray();

    private static void TypeCurrency(Shown s, string text)
    {
        s.Find<TextBox>("CurrencySearchBox").Text = text;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task ThePopupOfTheCurrencies_StandsUnderItsButton_WithTheSearchFieldAboveTheList() => UiTest.Run(() =>
    {
        var s   = ShowWithCurrencies();
        var box = s.Find<TextBox>("CurrencySearchBox");

        Assert.True(BoundsIn(box, s.Root).Top >= BoundsIn(s.Find<Button>("CurrenciesDropdownButton"), s.Root).Bottom, "under the button of the dropdown");
        Assert.True(BoundsIn(box, s.Root).Bottom <= BoundsIn(CurrencyBoxes(s).First(), s.Root).Top, "above the first currency");
        Assert.True(string.IsNullOrEmpty(box.PlaceholderText));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCurrenciesAreListedByCode_EachWithACheckboxShowingTheCodeAndTheName() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();

        Assert.Equal(["CHF · Swiss Franc", "EUR · Euro", "PLN · Zloty"], CurrencyBoxes(s).Select(b => (string)b.Content!).ToArray());
        Assert.All(CurrencyBoxes(s), b => Assert.True(b.IsEffectivelyVisible));
        Assert.All(CurrencyBoxes(s), b => Assert.False(b.IsChecked));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACheckbox_ChoosesTheCurrency_AndTheButtonsShowIt() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();

        CurrencyBox(s, "EUR · Euro").IsChecked         = true;
        CurrencyBox(s, "CHF · Swiss Franc").IsChecked  = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new CurrencyFilter(["EUR", "CHF"]), s.Filters.ChosenCurrencies);
        Assert.Equal("2", s.Find<Border>("CurrenciesBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal("2", s.Find<Border>("FilterBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.True(s.Visible("ClearFiltersButton"));
        Assert.True(s.Filters.IsCurrenciesOpen, "choosing leaves the popup open");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheBadgeOfTheCurrencies_IsShownOnlyWhenCurrenciesAreChosen_EvenWhenThePopupIsClosed() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();
        Assert.False(s.Visible("CurrenciesBadge"));

        CurrencyBox(s, "PLN · Zloty").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        s.Filters.IsCurrenciesOpen = false;
        Dispatcher.UIThread.RunJobs();

        Assert.True(s.Visible("CurrenciesBadge"));
        Assert.Equal("1", s.Find<Border>("CurrenciesBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.False(s.Visible("CategoriesBadge"));
        Assert.False(s.Visible("AccountsBadge"));
        Assert.False(s.Visible("TagsBadge"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Clear_UnchecksTheCurrencies() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();
        CurrencyBox(s, "EUR · Euro").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        s.Click(s.Find<Button>("ClearFiltersButton"));

        Assert.All(CurrencyBoxes(s), b => Assert.False(b.IsChecked));
        Assert.True(s.Filters.ChosenCurrencies.IsEmpty);
        Assert.False(s.Visible("CurrenciesBadge"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCheckboxes_FollowTheCurrenciesThatAreChosenElsewhere() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();

        s.Filters.Currencies.Single(c => c.Code == "PLN").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(CurrencyBox(s, "PLN · Zloty").IsChecked);
        Assert.False(CurrencyBox(s, "EUR · Euro").IsChecked);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTypedText_NarrowsTheListOfTheCurrencies_ByTheCodeAndByTheName() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();

        TypeCurrency(s, "pl");
        Assert.Equal(["PLN · Zloty"], VisibleCurrencies(s));

        TypeCurrency(s, "swiss");
        Assert.Equal(["CHF · Swiss Franc"], VisibleCurrencies(s));
        Assert.False(s.Visible("NoCurrenciesText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenNoCurrencyMatches_TheListSaysSo_AndOtherwiseDoesNot() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();
        Assert.False(s.Visible("NoCurrenciesText"));

        TypeCurrency(s, "zzz");
        Assert.True(s.Visible("NoCurrenciesText"));
        Assert.Equal("No currencies match.", s.Find<TextBlock>("NoCurrenciesText").Text);
        Assert.Empty(VisibleCurrencies(s));

        TypeCurrency(s, "euro");
        Assert.False(s.Visible("NoCurrenciesText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ACurrencyThatIsHiddenBySearch_StaysChosen_AndCounted() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();
        CurrencyBox(s, "PLN · Zloty").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        TypeCurrency(s, "euro");

        Assert.DoesNotContain("PLN · Zloty", VisibleCurrencies(s));
        Assert.Equal("1", s.Find<Border>("CurrenciesBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
        Assert.Equal(new CurrencyFilter(["PLN"]), s.Filters.ChosenCurrencies);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingThePopupOfTheCurrencies_ClearsItsField_AndTheListIsWholeWhenItOpensAgain() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();
        TypeCurrency(s, "euro");

        s.Click(s.Find<Button>("CurrenciesDropdownButton"));   // closes
        s.Click(s.Find<Button>("CurrenciesDropdownButton"));   // opens

        Assert.Equal("", s.Find<TextBox>("CurrencySearchBox").Text ?? "");
        Assert.Equal(3, VisibleCurrencies(s).Length);
        return Task.CompletedTask;
    });

    [Fact]
    public Task APopupOfTheCurrenciesThatIsDismissed_ClosesInTheModel_AndForgetsItsSearch() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();
        TypeCurrency(s, "euro");

        s.Find<Popup>("CurrenciesPopup").IsOpen = false;   // what the light dismiss does
        Dispatcher.UIThread.RunJobs();

        Assert.False(s.Filters.IsCurrenciesOpen);
        Assert.Equal("", s.Filters.CurrencySearchText);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSearchOfTheCurrencies_LeavesTheOtherListsAlone() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies();
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        TypeCurrency(s, "zzz");

        Assert.Equal(["No category", "Cars", "Fuel", "Food", "Old"], VisibleNames(s));
        Assert.False(s.Visible("NoCategoriesText"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AVeryLongListOfCurrencies_ScrollsInsteadOfGrowing() => UiTest.Run(() =>
    {
        var s = ShowWithCurrencies(extra: 40);

        var scroll = s.Find<ItemsControl>("CurrenciesList").FindAncestorOfType<ScrollViewer>()!;

        Assert.True(scroll.Bounds.Height <= 260 + 0.5, $"the list of the currencies should scroll: {scroll.Bounds.Height}");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        return Task.CompletedTask;
    });

    // ── choosing ────────────────────────────────────────────────────────────────────────

    [Fact]
    public Task ACheckbox_ChoosesTheCategory() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        s.Box("Food").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.True(Item(s.Filters, Food).IsChecked);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), s.Filters.ChosenCategories);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCheckboxOfNoCategory_ChoosesTheTransactionsWithoutOne() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        s.Box("No category").IsChecked = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new CategoryFilter([], includeNone: true), s.Filters.ChosenCategories);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheCheckboxes_FollowTheFilters() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        Item(s.Filters, Fuel).IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(s.Box("Fuel").IsChecked);

        s.Filters.ClearCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.All(s.Boxes(), b => Assert.False(b.IsChecked));
        return Task.CompletedTask;
    });

    // ── with the subcategories ──────────────────────────────────────────────────────────

    [Fact]
    public Task OnlyACategoryWithSubcategories_HasTheButtonWithSubcategories() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();

        var button = Assert.Single(s.WithSubcategoriesButtons());
        Assert.Same(Item(s.Filters, Cars), button.DataContext);
        Assert.Equal("with subcategories", button.Content);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtonWithSubcategories_ChoosesAllOfThem_AndASecondClickClearsThem() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();
        var button = s.WithSubcategoriesButtons().Single();

        s.Click(button);
        Assert.Equal(new CategoryFilter([Cars, Fuel], includeNone: false), s.Filters.ChosenCategories);
        Assert.True(s.Box("Cars").IsChecked);
        Assert.True(s.Box("Fuel").IsChecked);

        s.Click(button);
        Assert.False(s.Filters.IsActive);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButtonWithSubcategories_ShowsWhenTheyAreAllChosen() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        s.Filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();
        var button = s.WithSubcategoriesButtons().Single();
        Assert.DoesNotContain("selected", button.Classes);

        s.Click(button);
        Assert.Contains("selected", button.Classes);

        Item(s.Filters, Fuel).IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain("selected", button.Classes);
        return Task.CompletedTask;
    });

    // ── the reports ─────────────────────────────────────────────────────────────────────

    private static (Control View, ReportViewModelBase Vm) Create(int which, FakeReportAgent agent, ReportFilters filters) => which switch
    {
        0 => (new DrainByCategoryView(), new DrainByCategoryViewModel(agent, null, filters)),
        1 => (new DrainByPlaceView(),    new DrainByPlaceViewModel(agent, null, filters)),
        2 => (new GainByCategoryView(),  new GainByCategoryViewModel(agent, null, filters)),
        _ => (new GainByPayerView(),     new GainByPayerViewModel(agent, null, filters)),
    };

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task EveryReportShowsTheFilters_OfItsOwnModel(int which) => UiTest.Run(async () =>
    {
        var agent   = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var filters = Filters();
        var (view, vm) = Create(which, agent, filters);
        view.DataContext = vm;
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();

        var buttons = Assert.Single(view.GetVisualDescendants().OfType<ReportFilterButtons>());
        Assert.Same(vm, buttons.DataContext);
        Assert.Same(filters, vm.Filters);
        Assert.True(buttons.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "FilterToggleButton").IsEffectivelyVisible);
        var panel = Assert.Single(view.GetVisualDescendants().OfType<ReportFiltersView>());
        Assert.Same(vm, panel.DataContext);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task AChoiceInThePanel_LoadsTheOpenReportAgain(int which) => UiTest.Run(async () =>
    {
        var agent   = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var filters = Filters();
        filters.IsPanelOpen = true;
        filters.IsCategoriesOpen = true;
        var (view, vm) = Create(which, agent, filters);
        view.DataContext = vm;
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("categoryBox") && (b.Content as string) == "Food");

        box.IsChecked = true;
        await vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), agent.Filters[1].Categories);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task AnAccountChosenInThePanel_LoadsTheOpenReportAgain(int which) => UiTest.Run(async () =>
    {
        var agent   = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var filters = Filters();
        filters.LoadAccounts([new AccountChoice(Main, "Main", "EUR"), new AccountChoice(Cash, "Cash", "CHF")]);
        filters.IsPanelOpen = true;
        filters.IsAccountsOpen = true;
        var (view, vm) = Create(which, agent, filters);
        view.DataContext = vm;
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("accountBox") && (b.Content as string) == "Cash");

        box.IsChecked = true;
        await vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new AccountFilter([Cash]), agent.Filters[1].Accounts);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task ATagChosenInThePanel_LoadsTheOpenReportAgain(int which) => UiTest.Run(async () =>
    {
        var agent   = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var filters = Filters();
        filters.LoadTags([new Tag { Id = Holiday, Name = "holiday" }, new Tag { Id = Work, Name = "work" }]);
        filters.IsPanelOpen = true;
        filters.IsTagsOpen = true;
        var (view, vm) = Create(which, agent, filters);
        view.DataContext = vm;
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("tagBox") && (b.Content as string) == "work");

        box.IsChecked = true;
        await vm.ReloadTask;
        var all = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MatchAllButton");
        all.Command!.Execute(all.CommandParameter);
        await vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(3, agent.Filters.Count);
        Assert.Equal(new TagFilter([Work]), agent.Filters[1].Tags);
        Assert.Equal(new TagFilter([Work], TagMatch.All), agent.Filters[2].Tags);
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public Task ACurrencyChosenInThePanel_LoadsTheOpenReportAgain(int which) => UiTest.Run(async () =>
    {
        var agent   = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur()] };
        var filters = Filters();
        filters.LoadCurrencies([new CurrencyChoice("EUR", "Euro"), new CurrencyChoice("CHF", "Franc")]);
        filters.IsPanelOpen = true;
        filters.IsCurrenciesOpen = true;
        var (view, vm) = Create(which, agent, filters);
        view.DataContext = vm;
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("currencyBox") && (b.Content as string) == "CHF · Franc");

        box.IsChecked = true;
        await vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new CurrencyFilter(["CHF"]), agent.Filters[1].Currencies);
    });

    [Fact]
    public Task WhenNothingMatchesTheFilters_TheEmptyReportSaysSo() => UiTest.Run(async () =>
    {
        var agent   = new FakeReportAgent();
        var filters = Filters();
        var vm      = new DrainByPlaceViewModel(agent, null, filters);
        var view    = new DrainByPlaceView { DataContext = vm };
        var window  = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        var text = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "EmptyReportText");
        Assert.Equal("No expenses in this period.", text.Text);

        Item(filters, Food).IsChecked = true;
        await vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.True(text.IsEffectivelyVisible);
        Assert.Equal("No expenses match the filters.", text.Text);
    });

    [Fact]
    public Task TheChosenCategories_StayInThePanelOfTheNextReport() => UiTest.Run(async () =>
    {
        var agent   = new FakeReportAgent();
        var filters = Filters();
        filters.IsPanelOpen = true;
        Item(filters, Food).IsChecked = true;

        var vm     = new GainByPayerViewModel(agent, null, filters);
        var view   = new GainByPayerView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FilterPanel").IsEffectivelyVisible);
        var badge = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "CategoriesBadge");
        Assert.Equal("1", badge.GetVisualDescendants().OfType<TextBlock>().Single().Text);

        filters.IsCategoriesOpen = true;
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("categoryBox") && (b.Content as string) == "Food");
        Assert.True(box.IsChecked);
    });
}
