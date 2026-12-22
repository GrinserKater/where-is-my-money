using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>An entry of the list of the tags in the filters of the reports: a checkbox with the name of a tag.</summary>
public sealed partial class TagFilterItem : ObservableObject
{
    private readonly ReportFilters _owner;

    internal TagFilterItem(ReportFilters owner, Guid id, string name, bool isArchived)
    {
        _owner     = owner;
        Id         = id;
        Name       = name;
        IsArchived = isArchived;
    }

    public Guid Id { get; }

    public string Name { get; }

    /// <summary>The tag is archived: the list shows a mark, but the tag can be chosen like any other.</summary>
    public bool IsArchived { get; }

    /// <summary>The search of the tags leaves this one in the list.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; }

    /// <summary>The reports count the transactions that have this tag.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => _owner.ItemChanged();
}
