using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>
/// The filters of the reports: one choice for all of them, so that it stays when another report is opened. At the moment the categories
/// and the accounts; the next filter (tags) joins here. Nothing chosen means no filter.
/// </summary>
public sealed partial class ReportFilters : ObservableObject
{
    private readonly Dictionary<Guid, List<Guid>> _descendants = [];
    private readonly Dictionary<Guid, Guid[]>      _ancestors   = [];

    private CategoryFilter _chosen         = CategoryFilter.None;
    private AccountFilter  _chosenAccounts = AccountFilter.None;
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

    /// <summary>How many entries are chosen, categories and accounts together.</summary>
    public int ActiveCount => Categories.Count(c => c.IsChecked) + (NoCategory.IsChecked ? 1 : 0) + Accounts.Count(a => a.IsChecked);

    /// <summary>At least one filter is in use.</summary>
    public bool IsActive => ActiveCount > 0;

    /// <summary>The text that the list is narrowed to; empty is no search.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>The search has left nothing in the list, not even the entry "No category".</summary>
    public bool HasNoMatches => !NoCategory.IsShown && !Categories.Any(c => c.IsShown);

    partial void OnSearchTextChanged(string value) => ApplySearch();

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
    }

    /// <summary>The panel with the filters is open.</summary>
    [ObservableProperty]
    public partial bool IsPanelOpen { get; set; }

    [RelayCommand]
    private void TogglePanel() => IsPanelOpen = !IsPanelOpen;

    /// <summary>A panel that is closed forgets the search: the next time the whole list is there.</summary>
    partial void OnIsPanelOpenChanged(bool value)
    {
        if (!value)
            SearchText = string.Empty;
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

    /// <summary>Empties the filters.</summary>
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
        OnPropertyChanged(nameof(ActiveCount));
        OnPropertyChanged(nameof(IsActive));
        ClearCommand.NotifyCanExecuteChanged();
        foreach (var item in Categories)
            item.RefreshState();

        var categories = new CategoryFilter(Categories.Where(c => c.IsChecked).Select(c => c.Id), NoCategory.IsChecked);
        var accounts   = new AccountFilter(Accounts.Where(a => a.IsChecked).Select(a => a.Id));
        if (categories == _chosen && accounts == _chosenAccounts)
            return;

        _chosen         = categories;
        _chosenAccounts = accounts;
        FiltersChanged?.Invoke(this, EventArgs.Empty);
    }
}
