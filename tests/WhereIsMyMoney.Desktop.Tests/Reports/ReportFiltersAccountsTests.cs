using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The accounts in the filters of the reports (#88): the list, what the user chooses, and what the reports are told.</summary>
public class ReportFiltersAccountsTests
{
    private static readonly Guid Main    = Guid.CreateVersion7();
    private static readonly Guid Savings = Guid.CreateVersion7();
    private static readonly Guid Old     = Guid.CreateVersion7();
    private static readonly Guid Cash    = Guid.CreateVersion7();
    private static readonly Guid Food    = Guid.CreateVersion7();

    private static ReportFilters Loaded()
    {
        var filters = new ReportFilters();
        filters.LoadAccounts(
        [
            new AccountChoice(Main,    "Main",    "EUR"),
            new AccountChoice(Cash,    "Cash",    "CHF"),
            new AccountChoice(Savings, "Savings", "EUR", IsHidden: true),
            new AccountChoice(Old,     "Old",     "EUR", IsArchived: true),
        ]);
        filters.Load([new Category { Id = Food, Name = "Food" }]);
        return filters;
    }

    private static AccountFilterItem Account(ReportFilters filters, Guid id) => filters.Accounts.Single(a => a.Id == id);

    // ── the list ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void WithoutAccounts_TheListIsEmpty()
    {
        Assert.Empty(new ReportFilters().Accounts);
    }

    [Fact]
    public void TheList_KeepsTheOrderThatItIsGiven()
    {
        var filters = Loaded();

        Assert.Equal(["Main", "Cash", "Savings", "Old"], filters.Accounts.Select(a => a.Name));
    }

    [Fact]
    public void EveryAccount_HasItsNameAndItsCurrency()
    {
        var filters = Loaded();

        Assert.Equal("Cash", Account(filters, Cash).Name);
        Assert.Equal("CHF",  Account(filters, Cash).CurrencyCode);
        Assert.Equal("EUR",  Account(filters, Main).CurrencyCode);
    }

    [Fact]
    public void AHiddenAccount_HasTheMarkHidden_AnArchivedOneTheMarkArchived_TheOthersNone()
    {
        var filters = Loaded();

        Assert.Equal("hidden",   Account(filters, Savings).Mark);
        Assert.Equal("archived", Account(filters, Old).Mark);
        Assert.Null(Account(filters, Main).Mark);
    }

    [Fact]
    public void AnAccountThatIsHiddenAndArchived_HasTheMarkOfTheSidebar_Hidden()
    {
        var filters = new ReportFilters();
        filters.LoadAccounts([new AccountChoice(Main, "Main", "EUR", IsHidden: true, IsArchived: true)]);

        Assert.Equal("hidden", Account(filters, Main).Mark);
    }

    // ── nothing chosen ──────────────────────────────────────────────────────────────────

    [Fact]
    public void WithNoAccountChosen_NoFilterIsActive_AndTheReportsCountEveryAccount()
    {
        var filters = Loaded();

        Assert.False(filters.IsActive);
        Assert.Equal(0, filters.ActiveCount);
        Assert.True(filters.ChosenAccounts.IsEmpty);
    }

    // ── choosing ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ChoosingAnAccount_NarrowsTheReportsToIt()
    {
        var filters = Loaded();

        Account(filters, Cash).IsChecked = true;

        Assert.Equal(new AccountFilter([Cash]), filters.ChosenAccounts);
        Assert.True(filters.IsActive);
    }

    [Fact]
    public void SeveralAccounts_AreChosenTogether_HiddenAndArchivedOnesToo()
    {
        var filters = Loaded();

        Account(filters, Main).IsChecked    = true;
        Account(filters, Savings).IsChecked = true;
        Account(filters, Old).IsChecked     = true;

        Assert.Equal(new AccountFilter([Main, Savings, Old]), filters.ChosenAccounts);
    }

    [Fact]
    public void ClearingACheckbox_TakesTheAccountOutOfTheFilter()
    {
        var filters = Loaded();
        Account(filters, Main).IsChecked = true;

        Account(filters, Main).IsChecked = false;

        Assert.False(filters.IsActive);
        Assert.True(filters.ChosenAccounts.IsEmpty);
    }

    [Fact]
    public void TheAccountsAndTheCategories_AreChosenIndependently()
    {
        var filters = Loaded();

        Account(filters, Main).IsChecked = true;
        filters.Categories.Single().IsChecked = true;

        Assert.Equal(new AccountFilter([Main]), filters.ChosenAccounts);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), filters.ChosenCategories);

        Account(filters, Main).IsChecked = false;
        Assert.True(filters.ChosenAccounts.IsEmpty);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), filters.ChosenCategories);
    }

    // ── count, clear, event ─────────────────────────────────────────────────────────────

    [Fact]
    public void TheCount_AddsTheAccountsToTheCategories()
    {
        var filters = Loaded();

        Account(filters, Main).IsChecked = true;
        Account(filters, Cash).IsChecked = true;
        filters.Categories.Single().IsChecked = true;
        filters.NoCategory.IsChecked          = true;

        Assert.Equal(4, filters.ActiveCount);
    }

    [Fact]
    public void AnAccountAlone_MakesTheFiltersActive()
    {
        var filters = Loaded();
        var told    = new List<string?>();
        filters.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        Account(filters, Main).IsChecked = true;

        Assert.True(filters.IsActive);
        Assert.Equal(1, filters.ActiveCount);
        Assert.Contains(nameof(ReportFilters.ActiveCount), told);
        Assert.Contains(nameof(ReportFilters.IsActive), told);
    }

    [Fact]
    public void Clear_EmptiesTheAccountsToo()
    {
        var filters = Loaded();
        Account(filters, Main).IsChecked = true;
        Account(filters, Old).IsChecked  = true;
        filters.Categories.Single().IsChecked = true;

        filters.ClearCommand.Execute(null);

        Assert.False(filters.IsActive);
        Assert.True(filters.ChosenAccounts.IsEmpty);
        Assert.True(filters.ChosenCategories.IsEmpty);
        Assert.All(filters.Accounts, a => Assert.False(a.IsChecked));
    }

    [Fact]
    public void Clear_IsOfferedWhenOnlyAnAccountIsChosen()
    {
        var filters = Loaded();
        Assert.False(filters.ClearCommand.CanExecute(null));

        Account(filters, Main).IsChecked = true;

        Assert.True(filters.ClearCommand.CanExecute(null));
    }

    [Fact]
    public void Clear_WithOnlyAccountsChosen_TellsTheReportsOnce()
    {
        var filters = Loaded();
        Account(filters, Main).IsChecked = true;
        Account(filters, Cash).IsChecked = true;
        var count = 0;
        filters.FiltersChanged += (_, _) => count++;

        filters.ClearCommand.Execute(null);

        Assert.Equal(1, count);
    }

    [Fact]
    public void ACheckbox_IsToldWhenItChangesWhatTheReportsCount()
    {
        var filters = Loaded();
        var count   = 0;
        filters.FiltersChanged += (_, _) => count++;

        Account(filters, Main).IsChecked = true;
        Account(filters, Cash).IsChecked = true;
        Account(filters, Main).IsChecked = false;

        Assert.Equal(3, count);
    }

    [Fact]
    public void ClosingThePanel_KeepsTheChosenAccounts()
    {
        var filters = Loaded();
        filters.TogglePanelCommand.Execute(null);
        Account(filters, Main).IsChecked = true;

        filters.TogglePanelCommand.Execute(null);

        Assert.Equal(new AccountFilter([Main]), filters.ChosenAccounts);
    }

    [Fact]
    public void TheSearchOfTheCategories_DoesNotTouchTheAccounts()
    {
        var filters = Loaded();
        Account(filters, Main).IsChecked = true;

        filters.SearchText = "zzz";

        Assert.Equal(new AccountFilter([Main]), filters.ChosenAccounts);
        Assert.Equal(4, filters.Accounts.Count);
        Assert.True(filters.HasNoMatches);   // of the categories only
    }

    // ── loading again ───────────────────────────────────────────────────────────────────

    [Fact]
    public void LoadingAgain_KeepsTheChosenAccounts_AndTakesInTheNewNamesAndMarks()
    {
        var filters = Loaded();
        Account(filters, Main).IsChecked = true;
        var count = 0;
        filters.FiltersChanged += (_, _) => count++;

        filters.LoadAccounts(
        [
            new AccountChoice(Main, "Main account", "EUR", IsArchived: true),
            new AccountChoice(Cash, "Cash", "CHF"),
        ]);

        Assert.True(Account(filters, Main).IsChecked);
        Assert.Equal("Main account", Account(filters, Main).Name);
        Assert.Equal("archived", Account(filters, Main).Mark);
        Assert.Equal(["Main account", "Cash"], filters.Accounts.Select(a => a.Name));
        Assert.Equal(new AccountFilter([Main]), filters.ChosenAccounts);
        Assert.Equal(0, count);
    }

    [Fact]
    public void ADeletedAccount_LeavesTheFilter_AndTheReportsAreTold()
    {
        var filters = Loaded();
        Account(filters, Main).IsChecked = true;
        Account(filters, Cash).IsChecked = true;
        var count = 0;
        filters.FiltersChanged += (_, _) => count++;

        filters.LoadAccounts([new AccountChoice(Cash, "Cash", "CHF")]);

        Assert.Equal(new AccountFilter([Cash]), filters.ChosenAccounts);
        Assert.Equal(1, filters.ActiveCount);
        Assert.Equal(1, count);
    }

    [Fact]
    public void WhenTheLastChosenAccountIsDeleted_NoFilterIsActive()
    {
        var filters = Loaded();
        Account(filters, Main).IsChecked = true;

        filters.LoadAccounts([new AccountChoice(Cash, "Cash", "CHF")]);

        Assert.False(filters.IsActive);
        Assert.True(filters.ChosenAccounts.IsEmpty);
    }

    [Fact]
    public void LoadingTheCategories_KeepsTheChosenAccounts()
    {
        var filters = Loaded();
        Account(filters, Main).IsChecked = true;

        filters.Load([new Category { Id = Food, Name = "Food" }]);

        Assert.Equal(new AccountFilter([Main]), filters.ChosenAccounts);
        Assert.True(Account(filters, Main).IsChecked);
    }

    [Fact]
    public void LoadingTheAccounts_KeepsTheChosenCategories()
    {
        var filters = Loaded();
        filters.Categories.Single().IsChecked = true;

        filters.LoadAccounts([new AccountChoice(Main, "Main", "EUR")]);

        Assert.Equal(new CategoryFilter([Food], includeNone: false), filters.ChosenCategories);
    }
}
