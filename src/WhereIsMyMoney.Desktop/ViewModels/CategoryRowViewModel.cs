using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class CategoryRowViewModel : ArchivableRowViewModel
{
    public Guid?   ParentId   { get; init; }
    public string? ParentName { get; init; }
    public bool    IsChild    => ParentId.HasValue;

    public bool CanChangeParent { get; init; }
    public string? ParentChangeHint => CanChangeParent ? null : "Has subcategories";
    public IReadOnlyList<CategoryRowViewModel> EditParents { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowClearPendingParent))]
    public partial CategoryRowViewModel? PendingParent { get; set; }

    public bool ShowClearPendingParent => CanChangeParent && PendingParent is not null;

    [RelayCommand]
    private void ClearPendingParent() => PendingParent = null;
}
