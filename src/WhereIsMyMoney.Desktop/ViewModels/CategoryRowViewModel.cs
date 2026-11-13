using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class CategoryRowViewModel : ViewModelBase
{
    public Guid   Id         { get; init; }
    public Guid?  ParentId   { get; init; }
    public string? ParentName { get; init; }
    public bool   IsChild    => ParentId.HasValue;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    public partial string PendingName { get; set; } = string.Empty;

    public ICommand? StartEditCommand   { get; set; }
    public ICommand? ConfirmEditCommand { get; set; }
    public ICommand? CancelEditCommand  { get; set; }
    public ICommand? DeleteCommand      { get; set; }

    public override string ToString() => Name;
}
