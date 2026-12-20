using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>An entry of the list of the categories in the filters of the reports: a checkbox with the name of a category.</summary>
public sealed partial class CategoryFilterItem : ObservableObject
{
    private readonly ReportFilters _owner;

    internal CategoryFilterItem(ReportFilters owner, Guid id, string name, int depth, bool isArchived, bool hasSubcategories)
    {
        _owner           = owner;
        Id               = id;
        Name             = name;
        Depth            = depth;
        IsArchived       = isArchived;
        HasSubcategories = hasSubcategories;
    }

    /// <summary>The category; empty for the entry "No category".</summary>
    public Guid Id { get; }

    public string Name { get; }

    /// <summary>How deep the category lies: 0 for a category of the top level, 1 for its subcategory.</summary>
    public int Depth { get; }

    /// <summary>How far the entry is moved to the right under its category.</summary>
    public double IndentWidth => Depth * 24;

    public bool IsArchived { get; }

    /// <summary>The category has subcategories, so it can be chosen with them.</summary>
    public bool HasSubcategories { get; }

    private bool _isShown = true;

    /// <summary>The list shows the entry: it is not hidden by the search.</summary>
    public bool IsShown
    {
        get => _isShown;
        internal set => SetProperty(ref _isShown, value);
    }

    /// <summary>The reports count the transactions of this category.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    /// <summary>The category and all its subcategories are chosen: what the button "with subcategories" would do next is to clear them.</summary>
    public bool IsWithSubcategories => HasSubcategories && _owner.IsChosenWithSubcategories(this);

    /// <summary>Chooses the category with all its subcategories; when they are all chosen already, clears them.</summary>
    [RelayCommand]
    private void SelectWithSubcategories() => _owner.ToggleWithSubcategories(this);

    partial void OnIsCheckedChanged(bool value) => _owner.ItemChanged(this);

    internal void RefreshState() => OnPropertyChanged(nameof(IsWithSubcategories));
}
