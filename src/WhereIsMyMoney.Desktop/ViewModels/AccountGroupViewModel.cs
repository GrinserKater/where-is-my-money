using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class AccountGroupViewModel : ViewModelBase
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }

    public bool IsBuiltIn  => Id == Guid.Empty;
    public bool IsUserGroup => !IsBuiltIn;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCollapsed))]
    public partial bool IsExpanded { get; set; } = true;

    public bool IsCollapsed => !IsExpanded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotRenaming))]
    public partial bool IsRenaming { get; set; }

    public bool IsNotRenaming => !IsRenaming;

    [ObservableProperty]
    public partial string RenameText { get; set; } = string.Empty;

    public ObservableCollection<AccountRowViewModel> Accounts { get; } = [];
    public bool IsEmpty => Accounts.Count == 0;

    public Action<AccountGroupViewModel, string>? OnRenameConfirmed { get; set; }
    public Action<AccountGroupViewModel>?         OnDeleteRequested { get; set; }

    public AccountGroupViewModel()
    {
        Accounts.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void ToggleExpand() => IsExpanded = !IsExpanded;

    [RelayCommand]
    private void StartRename()
    {
        RenameText = Name;
        IsRenaming = true;
    }

    [RelayCommand]
    private void ConfirmRename()
    {
        var trimmed = FieldLimit.Cut(RenameText.Trim(), AccountGroup.MaxNameLength);
        if (!string.IsNullOrEmpty(trimmed))
            OnRenameConfirmed?.Invoke(this, trimmed);
        IsRenaming = false;
    }

    [RelayCommand]
    private void CancelRename() => IsRenaming = false;

    [RelayCommand]
    private void Delete() => OnDeleteRequested?.Invoke(this);
}
