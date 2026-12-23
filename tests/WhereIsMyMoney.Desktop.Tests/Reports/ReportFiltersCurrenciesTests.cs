using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The currencies in the filters of the reports (#111): the list, the search, what the user chooses, and what the reports are told.</summary>
public class ReportFiltersCurrenciesTests
{
    private static readonly Guid Food = Guid.CreateVersion7();
    private static readonly Guid Main = Guid.CreateVersion7();
    private static readonly Guid Work = Guid.CreateVersion7();

    private static ReportFilters Loaded()
    {
        var filters = new ReportFilters();
        filters.LoadCurrencies(
        [
            new CurrencyChoice("PLN", "Zloty"),
            new CurrencyChoice("EUR", "Euro"),
            new CurrencyChoice("CHF", "Swiss Franc"),
        ]);
        filters.Load([new Category { Id = Food, Name = "Food" }]);
        filters.LoadAccounts([new AccountChoice(Main, "Main", "EUR")]);
        filters.LoadTags([new Tag { Id = Work, Name = "work" }]);
        return filters;
    }

    private static CurrencyFilterItem Currency(ReportFilters filters, string code) => filters.Currencies.Single(c => c.Code == code);

    private static IEnumerable<string> ShownCodes(ReportFilters filters) => filters.Currencies.Where(c => c.IsShown).Select(c => c.Code);

    private static List<string> Told(ReportFilters filters)
    {
        var told = new List<string>();
        filters.PropertyChanged += (_, e) => told.Add(e.PropertyName!);
        return told;
    }

    // ── the list ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void WithoutCurrencies_TheListIsEmpty()
    {
        Assert.Empty(new ReportFilters().Currencies);
    }

    [Fact]
    public void TheList_IsInTheOrderOfTheCodes()
    {
        var filters = Loaded();

        Assert.Equal(["CHF", "EUR", "PLN"], filters.Currencies.Select(c => c.Code));
    }

    [Fact]
    public void EveryCurrency_ShowsItsCodeAndItsName()
    {
        var filters = Loaded();

        Assert.Equal("EUR · Euro", Currency(filters, "EUR").Display);
        Assert.Equal("CHF · Swiss Franc", Currency(filters, "CHF").Display);
        Assert.Equal("Euro", Currency(filters, "EUR").Name);
    }

    [Fact]
    public void ACurrencyWithoutAName_ShowsItsCodeOnly()
    {
        var filters = new ReportFilters();

        filters.LoadCurrencies([new CurrencyChoice("XYZ", "")]);

        Assert.Equal("XYZ", Currency(filters, "XYZ").Display);
    }

    [Fact]
    public void EveryCurrencyIsShown_AndNothingIsChosen_AtFirst()
    {
        var filters = Loaded();

        Assert.All(filters.Currencies, c => Assert.True(c.IsShown));
        Assert.All(filters.Currencies, c => Assert.False(c.IsChecked));
        Assert.True(filters.ChosenCurrencies.IsEmpty);
    }

    [Fact]
    public void AReloadedList_KeepsWhatIsChosen_ExceptForTheCurrenciesThatAreGone()
    {
        var filters = Loaded();
        Currency(filters, "EUR").IsChecked = true;
        Currency(filters, "PLN").IsChecked = true;

        filters.LoadCurrencies([new CurrencyChoice("EUR", "Euro"), new CurrencyChoice("CHF", "Swiss Franc")]);

        Assert.Equal(["CHF", "EUR"], filters.Currencies.Select(c => c.Code));
        Assert.Equal(new CurrencyFilter(["EUR"]), filters.ChosenCurrencies);
        Assert.Equal(1, filters.ChosenCurrencyCount);
    }

    [Fact]
    public void ARenamedCurrency_ShowsItsNewName_AndStaysChosen()
    {
        var filters = Loaded();
        Currency(filters, "EUR").IsChecked = true;

        filters.LoadCurrencies([new CurrencyChoice("EUR", "Euro (EU)")]);

        Assert.Equal("EUR · Euro (EU)", Currency(filters, "EUR").Display);
        Assert.True(Currency(filters, "EUR").IsChecked);
    }

    [Fact]
    public void ACurrencyThatIsGone_TellsTheReports_WhenItWasChosen()
    {
        var filters = Loaded();
        Currency(filters, "PLN").IsChecked = true;
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.LoadCurrencies([new CurrencyChoice("EUR", "Euro")]);

        Assert.Equal(1, changed);
        Assert.True(filters.ChosenCurrencies.IsEmpty);
    }

    [Fact]
    public void ACurrencyThatIsGone_TellsNoOne_WhenItWasNotChosen()
    {
        var filters = Loaded();
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.LoadCurrencies([new CurrencyChoice("EUR", "Euro")]);

        Assert.Equal(0, changed);
    }

    // ── what is chosen ──────────────────────────────────────────────────────────────────

    [Fact]
    public void TheChosenCurrencies_AreWhatTheReportsAreTold()
    {
        var filters = Loaded();

        Currency(filters, "EUR").IsChecked = true;
        Currency(filters, "CHF").IsChecked = true;

        Assert.Equal(new CurrencyFilter(["EUR", "CHF"]), filters.ChosenCurrencies);
        Assert.Equal(2, filters.ChosenCurrencyCount);
        Assert.True(filters.HasChosenCurrencies);
    }

    [Fact]
    public void ChoosingACurrency_TellsTheReportsOnce_AndSoDoesUnchoosingIt()
    {
        var filters = Loaded();
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        Currency(filters, "EUR").IsChecked = true;
        Assert.Equal(1, changed);

        Currency(filters, "EUR").IsChecked = false;
        Assert.Equal(2, changed);
    }

    [Fact]
    public void TheCountAndTheClearButton_FollowTheCurrencies()
    {
        var filters = Loaded();
        var told    = Told(filters);

        Assert.False(filters.HasChosenCurrencies);

        Currency(filters, "PLN").IsChecked = true;

        Assert.Equal(1, filters.ChosenCurrencyCount);
        Assert.True(filters.HasChosenCurrencies);
        Assert.Equal(1, filters.ActiveCount);
        Assert.True(filters.IsActive);
        Assert.True(filters.ClearCommand.CanExecute(null));
        Assert.Contains(nameof(ReportFilters.ChosenCurrencyCount), told);
        Assert.Contains(nameof(ReportFilters.HasChosenCurrencies), told);
    }

    [Fact]
    public void ActiveCount_CountsTheCurrenciesTogetherWithTheOtherFilters()
    {
        var filters = Loaded();

        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.Accounts.Single(a => a.Id == Main).IsChecked   = true;
        filters.Tags.Single(t => t.Id == Work).IsChecked       = true;
        Currency(filters, "EUR").IsChecked = true;
        Currency(filters, "CHF").IsChecked = true;

        Assert.Equal(5, filters.ActiveCount);
    }

    [Fact]
    public void Clear_EmptiesTheCurrencies_AndTellsTheReportsOnce()
    {
        var filters = Loaded();
        Currency(filters, "EUR").IsChecked = true;
        Currency(filters, "CHF").IsChecked = true;
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.ClearCommand.Execute(null);

        Assert.All(filters.Currencies, c => Assert.False(c.IsChecked));
        Assert.True(filters.ChosenCurrencies.IsEmpty);
        Assert.Equal(0, filters.ChosenCurrencyCount);
        Assert.False(filters.HasChosenCurrencies);
        Assert.Equal(1, changed);
    }

    [Fact]
    public void Clear_AlsoEmptiesTheOtherFilters()
    {
        var filters = Loaded();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.Tags.Single(t => t.Id == Work).IsChecked       = true;
        Currency(filters, "EUR").IsChecked = true;

        filters.ClearCommand.Execute(null);

        Assert.False(filters.IsActive);
        Assert.Equal(0, filters.ActiveCount);
    }

    // ── the search ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void WithoutASearch_EveryCurrencyIsShown()
    {
        var filters = Loaded();

        Assert.Equal("", filters.CurrencySearchText);
        Assert.Equal(3, ShownCodes(filters).Count());
        Assert.False(filters.CurrenciesHaveNoMatches);
    }

    [Fact]
    public void ABlankSearch_ShowsEveryCurrency()
    {
        var filters = Loaded();

        filters.CurrencySearchText = "   ";

        Assert.Equal(3, ShownCodes(filters).Count());
        Assert.False(filters.CurrenciesHaveNoMatches);
    }

    [Fact]
    public void TheSearch_LooksAtTheCode_IgnoringTheCase()
    {
        var filters = Loaded();

        filters.CurrencySearchText = "pl";

        Assert.Equal(["PLN"], ShownCodes(filters));
    }

    [Fact]
    public void TheSearch_LooksAtTheName_IgnoringTheCase()
    {
        var filters = Loaded();

        filters.CurrencySearchText = "SWISS";

        Assert.Equal(["CHF"], ShownCodes(filters));

        filters.CurrencySearchText = "o";   // Euro, Zloty, Swiss Franc has no "o"

        Assert.Equal(["EUR", "PLN"], ShownCodes(filters));
    }

    [Fact]
    public void WhenNothingMatches_TheListIsEmptyAndTheViewIsTold()
    {
        var filters = Loaded();
        var told    = Told(filters);

        filters.CurrencySearchText = "zzz";

        Assert.Empty(ShownCodes(filters));
        Assert.True(filters.CurrenciesHaveNoMatches);
        Assert.Contains(nameof(ReportFilters.CurrenciesHaveNoMatches), told);

        filters.CurrencySearchText = "";

        Assert.False(filters.CurrenciesHaveNoMatches);
    }

    [Fact]
    public void WithoutCurrencies_ABlankSearchHasNoMatchesToReport_ButATextHas()
    {
        var filters = new ReportFilters();

        Assert.False(filters.CurrenciesHaveNoMatches);

        filters.CurrencySearchText = "x";

        Assert.True(filters.CurrenciesHaveNoMatches);
    }

    [Fact]
    public void TheSearch_NeverChangesWhatIsChosen()
    {
        var filters = Loaded();
        Currency(filters, "PLN").IsChecked = true;
        var changed = 0;
        filters.FiltersChanged += (_, _) => changed++;

        filters.CurrencySearchText = "euro";   // PLN is hidden now, and still chosen

        Assert.False(Currency(filters, "PLN").IsShown);
        Assert.True(Currency(filters, "PLN").IsChecked);
        Assert.Equal(new CurrencyFilter(["PLN"]), filters.ChosenCurrencies);
        Assert.Equal(1, filters.ActiveCount);

        filters.CurrencySearchText = "";

        Assert.Equal(0, changed);
        Assert.True(Currency(filters, "PLN").IsChecked);
    }

    [Fact]
    public void AReloadedList_FollowsTheSearchThatIsOn()
    {
        var filters = Loaded();
        filters.CurrencySearchText = "eur";

        filters.LoadCurrencies([new CurrencyChoice("EUR", "Euro"), new CurrencyChoice("CHF", "Swiss Franc")]);

        Assert.Equal(["EUR"], ShownCodes(filters));
    }

    [Fact]
    public void TheSearchOfTheCurrencies_IsNotTheSearchOfTheOtherLists()
    {
        var filters = Loaded();

        filters.CurrencySearchText = "eur";

        Assert.Equal("", filters.SearchText);
        Assert.Equal("", filters.AccountSearchText);
        Assert.Equal("", filters.TagSearchText);
        Assert.True(filters.Accounts.All(a => a.IsShown));
        Assert.True(filters.Tags.All(t => t.IsShown));

        filters.CurrencySearchText = "";
        filters.SearchText        = "zzz";
        filters.AccountSearchText = "zzz";
        filters.TagSearchText     = "zzz";

        Assert.Equal(3, ShownCodes(filters).Count());
        Assert.False(filters.CurrenciesHaveNoMatches);
    }

    // ── the popup ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void ThePopup_IsClosedByDefault_AndTheButtonOpensAndClosesIt()
    {
        var filters = Loaded();
        Assert.False(filters.IsCurrenciesOpen);

        filters.ToggleCurrenciesCommand.Execute(null);
        Assert.True(filters.IsCurrenciesOpen);
        Assert.False(filters.IsCategoriesOpen);
        Assert.False(filters.IsAccountsOpen);
        Assert.False(filters.IsTagsOpen);

        filters.ToggleCurrenciesCommand.Execute(null);
        Assert.False(filters.IsCurrenciesOpen);
    }

    [Fact]
    public void ClosingThePopup_ClearsItsSearch_AndKeepsWhatIsChosen()
    {
        var filters = Loaded();
        filters.IsCurrenciesOpen   = true;
        filters.CurrencySearchText = "eur";
        Currency(filters, "EUR").IsChecked = true;

        Assert.Equal("eur", filters.CurrencySearchText);   // opened: it stays

        filters.IsCurrenciesOpen = false;

        Assert.Equal("", filters.CurrencySearchText);
        Assert.Equal(3, ShownCodes(filters).Count());
        Assert.True(Currency(filters, "EUR").IsChecked);
    }

    [Fact]
    public void ClosingThePopupOfTheCurrencies_LeavesTheOtherSearchesAlone()
    {
        var filters = Loaded();
        filters.IsCategoriesOpen   = true;
        filters.IsAccountsOpen     = true;
        filters.IsTagsOpen         = true;
        filters.IsCurrenciesOpen   = true;
        filters.SearchText         = "food";
        filters.AccountSearchText  = "main";
        filters.TagSearchText      = "work";
        filters.CurrencySearchText = "eur";

        filters.IsCurrenciesOpen = false;

        Assert.Equal("food", filters.SearchText);
        Assert.Equal("main", filters.AccountSearchText);
        Assert.Equal("work", filters.TagSearchText);
        Assert.Equal("",     filters.CurrencySearchText);
    }

    [Fact]
    public void ClosingAnotherPopup_LeavesTheSearchOfTheCurrenciesAlone()
    {
        var filters = Loaded();
        filters.IsCategoriesOpen   = true;
        filters.IsAccountsOpen     = true;
        filters.IsTagsOpen         = true;
        filters.IsCurrenciesOpen   = true;
        filters.CurrencySearchText = "eur";

        filters.IsCategoriesOpen = false;
        filters.IsAccountsOpen   = false;
        filters.IsTagsOpen       = false;

        Assert.Equal("eur", filters.CurrencySearchText);
    }

    [Fact]
    public void ClosingThePanel_ClosesThePopupOfTheCurrencies_AndClearsItsSearch_EvenWhenItWasNotOpen()
    {
        var filters = Loaded();
        filters.IsPanelOpen        = true;
        filters.IsCurrenciesOpen   = true;
        filters.CurrencySearchText = "eur";
        Currency(filters, "EUR").IsChecked = true;

        filters.TogglePanelCommand.Execute(null);

        Assert.False(filters.IsCurrenciesOpen);
        Assert.Equal("", filters.CurrencySearchText);
        Assert.True(Currency(filters, "EUR").IsChecked);

        filters.IsPanelOpen        = true;
        filters.CurrencySearchText = "chf";   // typed with no popup open

        filters.IsPanelOpen = false;

        Assert.Equal("", filters.CurrencySearchText);
    }
}
