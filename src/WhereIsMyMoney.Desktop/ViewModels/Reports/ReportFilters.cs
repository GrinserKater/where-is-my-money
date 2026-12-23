using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>
/// The filters of the reports: one choice for all of them, so that it stays when another report is opened. At the moment the categories
/// the accounts, the tags and the currencies, each in its own dropdown. Nothing chosen means no filter.
/// </summary>
public sealed partial class ReportFilters : ObservableObject
{
    private readonly Dictionary<Guid, List<Guid>> _descendants = [];
    private readonly Dictionary<Guid, Guid[]>      _ancestors   = [];

    private CategoryFilter _chosen         = CategoryFilter.None;
    private AccountFilter  _chosenAccounts = AccountFilter.None;
    private TagFilter      _chosenTags     = TagFilter.None;
    private CurrencyFilter _chosenCurrencies = CurrencyFilter.None;
    private int            _quiet;

    public ReportFilters()
    {
        NoCategory = new CategoryFilterItem(this, Guid.Empty, "No category", depth: 0, isArchived: false, hasSubcategories: false);
    }

    /// <summary>What the reports count has changed (not when a change leaves it as it was).</summary>
    public event EventHandler? FiltersChanged;

    /// <summary>The categories that can be chosen: each category of the top level followed by its subcategories, by name.</summary>
    public ObservableCollection<CategoryFilterItem> Categories { get; } = [];

    /// <summary>The entry for the transactions that have no category.</summary>
    public CategoryFilterItem NoCategory { get; }

    /// <summary>What the reports are told about the categories.</summary>
    public CategoryFilter ChosenCategories => _chosen;

    /// <summary>The accounts that can be chosen, in the order of the sidebar.</summary>
    public ObservableCollection<AccountFilterItem> Accounts { get; } = [];

    /// <summary>What the reports are told about the accounts.</summary>
    public AccountFilter ChosenAccounts => _chosenAccounts;

    /// <summary>The tags that can be chosen, by name.</summary>
    public ObservableCollection<TagFilterItem> Tags { get; } = [];

    /// <summary>What the reports are told about the tags: the chosen ones and whether a transaction needs any or all of them.</summary>
    public TagFilter ChosenTags => _chosenTags;

    /// <summary>The currencies that can be chosen (those that have an account), by code.</summary>
    public ObservableCollection<CurrencyFilterItem> Currencies { get; } = [];

    /// <summary>What the reports are told about the currencies.</summary>
    public CurrencyFilter ChosenCurrencies => _chosenCurrencies;

    /// <summary>How many entries are chosen in the list of the categories, "No category" included.</summary>
    public int ChosenCategoryCount => Categories.Count(c => c.IsChecked) + (NoCategory.IsChecked ? 1 : 0);

    /// <summary>How many entries are chosen in the list of the accounts.</summary>
    public int ChosenAccountCount => Accounts.Count(a => a.IsChecked);

    /// <summary>How many tags are chosen.</summary>
    public int ChosenTagCount => Tags.Count(t => t.IsChecked);

    /// <summary>Something is chosen in the list of the tags.</summary>
    public bool HasChosenTags => ChosenTagCount > 0;

    /// <summary>How many currencies are chosen.</summary>
    public int ChosenCurrencyCount => Currencies.Count(c => c.IsChecked);

    /// <summary>Something is chosen in the list of the currencies.</summary>
    public bool HasChosenCurrencies => ChosenCurrencyCount > 0;

    /// <summary>Something is chosen in the list of the categories.</summary>
    public bool HasChosenCategories => ChosenCategoryCount > 0;

    /// <summary>Something is chosen in the list of the accounts.</summary>
    public bool HasChosenAccounts => ChosenAccountCount > 0;

    /// <summary>How many entries are chosen, categories, accounts, tags and currencies together (the match of the tags is not one).</summary>
    public int ActiveCount => ChosenCategoryCount + ChosenAccountCount + ChosenTagCount + ChosenCurrencyCount;

    /// <summary>At least one filter is in use.</summary>
    public bool IsActive => ActiveCount > 0;

    /// <summary>The text that the list is narrowed to; empty is no search.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>The search has left nothing in the list, not even the entry "No category".</summary>
    public bool HasNoMatches => !NoCategory.IsShown && !Categories.Any(c => c.IsShown);

    partial void OnSearchTextChanged(string value) => ApplySearch();

    /// <summary>Whether a transaction needs at least one of the chosen tags or every one of them; it counts only when tags are chosen.</summary>
    [ObservableProperty]
    public partial TagMatch TagsMatch { get; set; } = TagMatch.Any;

    public bool IsMatchAny => TagsMatch == TagMatch.Any;

    public bool IsMatchAll => TagsMatch == TagMatch.All;

    partial void OnTagsMatchChanged(TagMatch value)
    {
        OnPropertyChanged(nameof(IsMatchAny));
        OnPropertyChanged(nameof(IsMatchAll));
        ItemChanged();
    }

    [RelayCommand]
    private void MatchAnyTags() => TagsMatch = TagMatch.Any;

    [RelayCommand]
    private void MatchAllTags() => TagsMatch = TagMatch.All;

    /// <summary>The text that the list of the currencies is narrowed to (by the code and by the name); empty is no search.</summary>
    [ObservableProperty]
    public partial string CurrencySearchText { get; set; } = string.Empty;

    /// <summary>The search has left nothing in the list of the currencies.</summary>
    public bool CurrenciesHaveNoMatches => !string.IsNullOrWhiteSpace(CurrencySearchText) && !Currencies.Any(c => c.IsShown);

    partial void OnCurrencySearchTextChanged(string value) => ApplyCurrencySearch();

    /// <summary>The text that the list of the tags is narrowed to (by the name); empty is no search.</summary>
    [ObservableProperty]
    public partial string TagSearchText { get; set; } = string.Empty;

    /// <summary>The search has left nothing in the list of the tags.</summary>
    public bool TagsHaveNoMatches => !string.IsNullOrWhiteSpace(TagSearchText) && !Tags.Any(t => t.IsShown);

    partial void OnTagSearchTextChanged(string value) => ApplyTagSearch();

    /// <summary>The text that the list of the accounts is narrowed to (by the name); empty is no search.</summary>
    [ObservableProperty]
    public partial string AccountSearchText { get; set; } = string.Empty;

    /// <summary>The search has left nothing in the list of the accounts.</summary>
    public bool AccountsHaveNoMatches => !string.IsNullOrWhiteSpace(AccountSearchText) && !Accounts.Any(a => a.IsShown);

    partial void OnAccountSearchTextChanged(string value) => ApplyAccountSearch();

    /// <summary>Rebuilds the list of the categories; what was chosen stays, except for the categories that are gone.</summary>
    public void Load(IReadOnlyList<Category> categories)
    {
        var chosen = Categories.Where(c => c.IsChecked).Select(c => c.Id).ToHashSet();

        var ids      = categories.Select(c => c.Id).ToHashSet();
        var children = categories.Where(c => c.ParentId is { } p && ids.Contains(p)).ToLookup(c => c.ParentId!.Value);
        var roots    = categories.Where(c => c.ParentId is not { } p || !ids.Contains(p)).OrderBy(c => c.Name);

        _descendants.Clear();
        _ancestors.Clear();
        _quiet++;
        try
        {
            Categories.Clear();
            foreach (var root in roots)
                Add(root, depth: 0, above: []);

            foreach (var item in Categories)
                item.IsChecked = chosen.Contains(item.Id);
        }
        finally
        {
            _quiet--;
        }

        Refresh();
        ApplySearch();

        void Add(Category category, int depth, Guid[] above)
        {
            var subs = children[category.Id].OrderBy(c => c.Name).ToList();
            Categories.Add(new CategoryFilterItem(this, category.Id, category.Name, depth, category.IsArchived, subs.Count > 0));
            _ancestors[category.Id] = above;
            var below = new List<Guid>();
            foreach (var sub in subs)
            {
                below.Add(sub.Id);
                Add(sub, depth + 1, [..above, category.Id]);
                below.AddRange(_descendants[sub.Id]);
            }
            _descendants[category.Id] = below;
        }
    }

    /// <summary>Rebuilds the list of the accounts; what was chosen stays, except for the accounts that are gone.</summary>
    public void LoadAccounts(IReadOnlyList<AccountChoice> accounts)
    {
        var chosen = Accounts.Where(a => a.IsChecked).Select(a => a.Id).ToHashSet();

        _quiet++;
        try
        {
            Accounts.Clear();
            foreach (var account in accounts)
                Accounts.Add(new AccountFilterItem(this, account) { IsChecked = chosen.Contains(account.Id) });
        }
        finally
        {
            _quiet--;
        }

        Refresh();
        ApplyAccountSearch();
    }

    /// <summary>Rebuilds the list of the tags; what was chosen stays, except for the tags that are gone.</summary>
    public void LoadTags(IReadOnlyList<Tag> tags)
    {
        var chosen = Tags.Where(t => t.IsChecked).Select(t => t.Id).ToHashSet();

        _quiet++;
        try
        {
            Tags.Clear();
            foreach (var tag in tags.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
                Tags.Add(new TagFilterItem(this, tag.Id, tag.Name, tag.IsArchived) { IsChecked = chosen.Contains(tag.Id) });
        }
        finally
        {
            _quiet--;
        }

        Refresh();
        ApplyTagSearch();
    }

    /// <summary>Rebuilds the list of the currencies; what was chosen stays, except for the currencies that are gone.</summary>
    public void LoadCurrencies(IReadOnlyList<CurrencyChoice> currencies)
    {
        var chosen = Currencies.Where(c => c.IsChecked).Select(c => c.Code).ToHashSet(StringComparer.Ordinal);

        _quiet++;
        try
        {
            Currencies.Clear();
            foreach (var currency in currencies.OrderBy(c => c.Code, StringComparer.Ordinal))
                Currencies.Add(new CurrencyFilterItem(this, currency) { IsChecked = chosen.Contains(currency.Code) });
        }
        finally
        {
            _quiet--;
        }

        Refresh();
        ApplyCurrencySearch();
    }

    /// <summary>The panel with the filters is open.</summary>
    [ObservableProperty]
    public partial bool IsPanelOpen { get; set; }

    [RelayCommand]
    private void TogglePanel() => IsPanelOpen = !IsPanelOpen;

    /// <summary>The popup of the categories is open.</summary>
    [ObservableProperty]
    public partial bool IsCategoriesOpen { get; set; }

    /// <summary>The popup of the accounts is open.</summary>
    [ObservableProperty]
    public partial bool IsAccountsOpen { get; set; }

    /// <summary>The popup of the tags is open.</summary>
    [ObservableProperty]
    public partial bool IsTagsOpen { get; set; }

    /// <summary>The popup of the currencies is open.</summary>
    [ObservableProperty]
    public partial bool IsCurrenciesOpen { get; set; }

    [RelayCommand]
    private void ToggleCurrencies() => IsCurrenciesOpen = !IsCurrenciesOpen;

    partial void OnIsCurrenciesOpenChanged(bool value)
    {
        if (!value)
            CurrencySearchText = string.Empty;
    }

    [RelayCommand]
    private void ToggleTags() => IsTagsOpen = !IsTagsOpen;

    partial void OnIsTagsOpenChanged(bool value)
    {
        if (!value)
            TagSearchText = string.Empty;
    }

    [RelayCommand]
    private void ToggleCategories() => IsCategoriesOpen = !IsCategoriesOpen;

    [RelayCommand]
    private void ToggleAccounts() => IsAccountsOpen = !IsAccountsOpen;

    /// <summary>A popup that is closed forgets its search: the next time the whole list is there.</summary>
    partial void OnIsCategoriesOpenChanged(bool value)
    {
        if (!value)
            SearchText = string.Empty;
    }

    partial void OnIsAccountsOpenChanged(bool value)
    {
        if (!value)
            AccountSearchText = string.Empty;
    }

    /// <summary>A panel that is closed takes its popups with it.</summary>
    partial void OnIsPanelOpenChanged(bool value)
    {
        if (value)
            return;

        IsCategoriesOpen  = false;
        IsAccountsOpen    = false;
        IsTagsOpen        = false;
        IsCurrenciesOpen  = false;
        SearchText        = string.Empty;
        AccountSearchText = string.Empty;
        TagSearchText     = string.Empty;
        CurrencySearchText = string.Empty;
    }

    /// <summary>
    /// Shows the entries whose names contain the text, each with its subcategories and with the categories above it. The search changes only
    /// what is shown: what is chosen stays chosen.
    /// </summary>
    private void ApplySearch()
    {
        var text   = SearchText;
        var all    = string.IsNullOrWhiteSpace(text);
        var shown  = new HashSet<Guid>();

        foreach (var item in Categories.Where(c => all || c.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)))
        {
            shown.Add(item.Id);
            shown.UnionWith(_descendants[item.Id]);
            shown.UnionWith(_ancestors[item.Id]);
        }

        foreach (var item in Categories)
            item.IsShown = shown.Contains(item.Id);
        NoCategory.IsShown = all || NoCategory.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);

        OnPropertyChanged(nameof(HasNoMatches));
    }

    /// <summary>Shows the accounts whose names contain the text. The search changes only what is shown: what is chosen stays chosen.</summary>
    private void ApplyAccountSearch()
    {
        var text = AccountSearchText;
        var all  = string.IsNullOrWhiteSpace(text);

        foreach (var account in Accounts)
            account.IsShown = all || account.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);

        OnPropertyChanged(nameof(AccountsHaveNoMatches));
    }

    /// <summary>Shows the tags whose names contain the text. The search changes only what is shown: what is chosen stays chosen.</summary>
    private void ApplyTagSearch()
    {
        var text = TagSearchText;
        var all  = string.IsNullOrWhiteSpace(text);

        foreach (var tag in Tags)
            tag.IsShown = all || tag.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);

        OnPropertyChanged(nameof(TagsHaveNoMatches));
    }

    /// <summary>Shows the currencies whose codes or names contain the text. The search changes only what is shown: what is chosen stays chosen.</summary>
    private void ApplyCurrencySearch()
    {
        var text = CurrencySearchText;
        var all  = string.IsNullOrWhiteSpace(text);

        foreach (var currency in Currencies)
            currency.IsShown = all
                || currency.Code.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || currency.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase);

        OnPropertyChanged(nameof(CurrenciesHaveNoMatches));
    }

    /// <summary>Empties the filters; the tags go back to "any of them".</summary>
    [RelayCommand(CanExecute = nameof(IsActive))]
    private void Clear()
    {
        _quiet++;
        try
        {
            foreach (var item in Categories)
                item.IsChecked = false;
            NoCategory.IsChecked = false;
            foreach (var account in Accounts)
                account.IsChecked = false;
            foreach (var tag in Tags)
                tag.IsChecked = false;
            foreach (var currency in Currencies)
                currency.IsChecked = false;
            TagsMatch = TagMatch.Any;
        }
        finally
        {
            _quiet--;
        }

        Refresh();
    }

    internal void ItemChanged()
    {
        if (_quiet == 0)
            Refresh();
    }

    internal bool IsChosenWithSubcategories(CategoryFilterItem item) =>
        item.IsChecked && _descendants.TryGetValue(item.Id, out var below) && below.All(IsChecked);

    private bool IsChecked(Guid id) => Categories.First(c => c.Id == id).IsChecked;

    internal void ToggleWithSubcategories(CategoryFilterItem item)
    {
        var clear = IsChosenWithSubcategories(item);
        var ids   = new List<Guid> { item.Id };
        ids.AddRange(_descendants[item.Id]);

        _quiet++;
        try
        {
            foreach (var entry in Categories.Where(c => ids.Contains(c.Id)))
                entry.IsChecked = !clear;
        }
        finally
        {
            _quiet--;
        }

        Refresh();
    }

    /// <summary>Takes in what is chosen now: tells the view about the count and the reports when what they count has changed.</summary>
    private void Refresh()
    {
        OnPropertyChanged(nameof(ChosenCategoryCount));
        OnPropertyChanged(nameof(ChosenAccountCount));
        OnPropertyChanged(nameof(ChosenTagCount));
        OnPropertyChanged(nameof(HasChosenTags));
        OnPropertyChanged(nameof(ChosenCurrencyCount));
        OnPropertyChanged(nameof(HasChosenCurrencies));
        OnPropertyChanged(nameof(HasChosenCategories));
        OnPropertyChanged(nameof(HasChosenAccounts));
        OnPropertyChanged(nameof(ActiveCount));
        OnPropertyChanged(nameof(IsActive));
        ClearCommand.NotifyCanExecuteChanged();
        foreach (var item in Categories)
            item.RefreshState();

        var categories = new CategoryFilter(Categories.Where(c => c.IsChecked).Select(c => c.Id), NoCategory.IsChecked);
        var accounts   = new AccountFilter(Accounts.Where(a => a.IsChecked).Select(a => a.Id));
        var tags       = new TagFilter(Tags.Where(t => t.IsChecked).Select(t => t.Id), TagsMatch);
        var currencies = new CurrencyFilter(Currencies.Where(c => c.IsChecked).Select(c => c.Code));
        if (categories == _chosen && accounts == _chosenAccounts && tags == _chosenTags && currencies == _chosenCurrencies)
            return;

        _chosen         = categories;
        _chosenAccounts = accounts;
        _chosenTags     = tags;
        _chosenCurrencies = currencies;
        FiltersChanged?.Invoke(this, EventArgs.Empty);
    }
}
