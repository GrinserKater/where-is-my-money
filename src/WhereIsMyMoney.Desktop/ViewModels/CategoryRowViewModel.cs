using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class CategoryRowViewModel : ViewModelBase
{
    public Guid   Id         { get; init; }
    public Guid?  ParentId   { get; init; }
    public string? ParentName { get; init; }
    public bool   IsChild    => ParentId.HasValue;
    public bool   IsArchived { get; init; }

    public string NameColor => IsArchived ? "#5A5A6E" : "#F0F0F5";

    public bool ArchivesOnDelete { get; init; }
    public bool ShowDelete  => !IsArchived && !ArchivesOnDelete;
    public bool ShowArchive => !IsArchived && ArchivesOnDelete;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    public partial string PendingName { get; set; } = string.Empty;

    public bool CanChangeParent { get; init; }
    public string? ParentChangeHint => CanChangeParent ? null : "Has subcategories";
    public IReadOnlyList<CategoryRowViewModel> EditParents { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowClearPendingParent))]
    public partial CategoryRowViewModel? PendingParent { get; set; }

    public bool ShowClearPendingParent => CanChangeParent && PendingParent is not null;

    [RelayCommand]
    private void ClearPendingParent() => PendingParent = null;

    public ICommand? StartEditCommand   { get; set; }
    public ICommand? ConfirmEditCommand { get; set; }
    public ICommand? CancelEditCommand  { get; set; }
    public ICommand? DeleteCommand      { get; set; }
    public ICommand? UnarchiveCommand   { get; set; }

    public override string ToString() => Name;
}
