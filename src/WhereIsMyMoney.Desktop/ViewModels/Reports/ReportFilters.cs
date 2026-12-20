using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>
/// The filters of the reports: one choice for all of them, so that it stays when another report is opened. At the moment the categories;
/// the next filters (accounts, tags) join here. Nothing chosen means no filter.
/// </summary>
public sealed partial class ReportFilters : ObservableObject
{
    private readonly Dictionary<Guid, List<Guid>> _descendants = [];

    private CategoryFilter _chosen = CategoryFilter.None;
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

    /// <summary>How many entries are chosen.</summary>
    public int ActiveCount => Categories.Count(c => c.IsChecked) + (NoCategory.IsChecked ? 1 : 0);

    /// <summary>At least one filter is in use.</summary>
    public bool IsActive => ActiveCount > 0;

    /// <summary>Rebuilds the list of the categories; what was chosen stays, except for the categories that are gone.</summary>
    public void Load(IReadOnlyList<Category> categories)
    {
        var chosen = Categories.Where(c => c.IsChecked).Select(c => c.Id).ToHashSet();

        var ids      = categories.Select(c => c.Id).ToHashSet();
        var children = categories.Where(c => c.ParentId is { } p && ids.Contains(p)).ToLookup(c => c.ParentId!.Value);
        var roots    = categories.Where(c => c.ParentId is not { } p || !ids.Contains(p)).OrderBy(c => c.Name);

        _descendants.Clear();
        _quiet++;
        try
        {
            Categories.Clear();
            foreach (var root in roots)
                Add(root, depth: 0);

            foreach (var item in Categories)
                item.IsChecked = chosen.Contains(item.Id);
        }
        finally
        {
            _quiet--;
        }

        Refresh();

        void Add(Category category, int depth)
        {
            var subs = children[category.Id].OrderBy(c => c.Name).ToList();
            Categories.Add(new CategoryFilterItem(this, category.Id, category.Name, depth, category.IsArchived, subs.Count > 0));
            var below = new List<Guid>();
            foreach (var sub in subs)
            {
                below.Add(sub.Id);
                Add(sub, depth + 1);
                below.AddRange(_descendants[sub.Id]);
            }
            _descendants[category.Id] = below;
        }
    }

    /// <summary>The panel with the filters is open.</summary>
    [ObservableProperty]
    public partial bool IsPanelOpen { get; set; }

    [RelayCommand]
    private void TogglePanel() => IsPanelOpen = !IsPanelOpen;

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
        }
        finally
        {
            _quiet--;
        }

        Refresh();
    }

    internal void ItemChanged(CategoryFilterItem item)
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

        var now = new CategoryFilter(Categories.Where(c => c.IsChecked).Select(c => c.Id), NoCategory.IsChecked);
        if (now == _chosen)
            return;

        _chosen = now;
        FiltersChanged?.Invoke(this, EventArgs.Empty);
    }
}
