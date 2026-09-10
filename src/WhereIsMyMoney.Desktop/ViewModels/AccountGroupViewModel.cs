using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class AccountGroupViewModel : ViewModelBase
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCollapsed))]
    public partial bool IsExpanded { get; set; } = true;

    public bool IsCollapsed => !IsExpanded;

    public ObservableCollection<AccountRowViewModel> Accounts { get; } = [];

    public bool IsEmpty => Accounts.Count == 0;

    public AccountGroupViewModel()
    {
        Accounts.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void ToggleExpand() => IsExpanded = !IsExpanded;
}
