using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The filters as the user sees them in the header of a report (#87): the button, the panel with the categories, Clear.</summary>
public class ReportFiltersViewTests
{
    private static readonly Guid Cars    = Guid.CreateVersion7();
    private static readonly Guid Fuel    = Guid.CreateVersion7();
    private static readonly Guid Food    = Guid.CreateVersion7();
    private static readonly Guid Old     = Guid.CreateVersion7();

    private sealed record Shown(Control Root, ReportFilters Filters, FakeReportAgent Agent, ReportViewModelBase Vm)
    {
        public T Find<T>(string name) where T : Control => Root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public bool Visible(string name) =>
            Root.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

        /// <summary>The checkboxes of the list, in the order of the list, the entry "No category" first.</summary>
        public List<CheckBox> Boxes() => Root.GetVisualDescendants().OfType<CheckBox>().Where(b => b.Classes.Contains("categoryBox")).ToList();

        public CheckBox Box(string name) => Boxes().Single(b => (b.Content as string) == name);

        public List<Button> WithSubcategoriesButtons() =>
            Root.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("withSubcategories") && b.IsEffectivelyVisible).ToList();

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
    private static Shown Show(ReportFilters? filters = null, double width = 900)
    {
        filters ??= Filters();
        var agent  = new FakeReportAgent();
        var vm     = new DrainByCategoryViewModel(agent, null, filters);
        var view   = new StackPanel { Spacing = 18, DataContext = vm, Children = { new ReportPeriodView(), new ReportFiltersView() } };
        var window = new Window { Content = view, Width = width, Height = 700 };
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
    public Task ThePanelHasASectionForTheCategories() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("CATEGORIES", s.Find<Border>("FilterPanel").GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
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
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["No category", "Cars", "Fuel", "Food", "Old"], s.Boxes().Select(b => (string)b.Content!).ToArray());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSubcategoryIsIndentedUnderItsCategory() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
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
        Dispatcher.UIThread.RunJobs();

        var marks = s.Root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("archivedMark") && t.IsEffectivelyVisible).ToList();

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
        Dispatcher.UIThread.RunJobs();
        return s;
    }

    private static void Type(Shown s, string text)
    {
        s.Find<TextBox>("CategorySearchBox").Text = text;
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task ThePanelHasASearchFieldAboveTheList_WithoutAHintText() => UiTest.Run(() =>
    {
        var s   = ShowOpen();
        var box = s.Find<TextBox>("CategorySearchBox");

        Assert.True(box.IsEffectivelyVisible);
        Assert.True(string.IsNullOrEmpty(box.PlaceholderText));
        Assert.True(string.IsNullOrEmpty(box.Text));
        Assert.True(BoundsIn(box, s.Root).Bottom <= BoundsIn(s.Boxes().First(), s.Root).Top, "above the first entry");
        Assert.True(BoundsIn(box, s.Root).Top >= BoundsIn(s.Find<Border>("FilterPanel").GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "CATEGORIES"), s.Root).Bottom,
            "under the title of the section");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSearchField_IsHiddenWithThePanel() => UiTest.Run(() =>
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
    public Task ClosingThePanel_ClearsTheField_AndTheListIsWholeWhenItOpensAgain() => UiTest.Run(() =>
    {
        var s = ShowOpen();
        Type(s, "fuel");

        s.Click(s.Find<Button>("FilterToggleButton"));   // closes
        s.Click(s.Find<Button>("FilterToggleButton"));   // opens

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
        var s = Show(filters);
        Dispatcher.UIThread.RunJobs();
        return s;
    }

    private static List<CheckBox> AccountBoxes(Shown s) =>
        s.Root.GetVisualDescendants().OfType<CheckBox>().Where(b => b.Classes.Contains("accountBox")).ToList();

    private static CheckBox AccountBox(Shown s, string name) => AccountBoxes(s).Single(b => (b.Content as string) == name);

    private static Grid RowOf(Control box) => box.FindAncestorOfType<Grid>()!;

    [Fact]
    public Task ThePanelHasASectionForTheAccounts_UnderTheCategories() => UiTest.Run(() =>
    {
        var s      = ShowWithAccounts();
        var panel  = s.Find<Border>("FilterPanel");
        var titles = panel.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text is "CATEGORIES" or "ACCOUNTS").ToList();

        Assert.Equal(["CATEGORIES", "ACCOUNTS"], titles.Select(t => t.Text!).ToArray());
        Assert.True(BoundsIn(titles[1], s.Root).Top > BoundsIn(s.Box("Old"), s.Root).Bottom, "under the list of the categories");
        Assert.True(BoundsIn(titles[1], s.Root).Bottom <= BoundsIn(AccountBoxes(s).First(), s.Root).Top, "above the first account");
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
    public Task TheAccountsAreHiddenWithThePanel() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts();
        Assert.Equal(4, AccountBoxes(s).Count(b => b.IsEffectivelyVisible));

        s.Filters.IsPanelOpen = false;
        Dispatcher.UIThread.RunJobs();

        Assert.All(AccountBoxes(s), b => Assert.False(b.IsEffectivelyVisible));
        return Task.CompletedTask;
    });

    [Fact]
    public Task AVeryLongListOfAccounts_ScrollsInsteadOfGrowing() => UiTest.Run(() =>
    {
        var s = ShowWithAccounts(extra: 40);

        var list = s.Find<ItemsControl>("AccountsList");
        var scroll = list.FindAncestorOfType<ScrollViewer>()!;

        Assert.True(scroll.Bounds.Height <= 200 + 0.5, $"the list of the accounts should scroll: {scroll.Bounds.Height}");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
        return Task.CompletedTask;
    });

    // ── choosing ────────────────────────────────────────────────────────────────────────

    [Fact]
    public Task ACheckbox_ChoosesTheCategory() => UiTest.Run(() =>
    {
        var s = Show();
        s.Filters.IsPanelOpen = true;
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
        var (view, vm) = Create(which, agent, filters);
        view.DataContext = vm;
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        var box = view.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("categoryBox") && (b.Content as string) == "Food");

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
        var (view, vm) = Create(which, agent, filters);
        view.DataContext = vm;
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        var box = view.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("accountBox") && (b.Content as string) == "Cash");

        box.IsChecked = true;
        await vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new AccountFilter([Cash]), agent.Filters[1].Accounts);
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

        var box = view.GetVisualDescendants().OfType<CheckBox>().Single(b => b.Classes.Contains("categoryBox") && (b.Content as string) == "Food");
        Assert.True(box.IsChecked);
        Assert.True(view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "FilterPanel").IsEffectivelyVisible);
    });
}
