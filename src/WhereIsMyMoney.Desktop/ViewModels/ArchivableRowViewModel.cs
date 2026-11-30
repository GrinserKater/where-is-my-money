using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class ArchivableRowViewModel : ViewModelBase
{
    public Guid Id         { get; init; }
    public bool IsArchived { get; init; }

    public string NameColor => IsArchived ? "#5A5A6E" : "#F0F0F5";

    /// <summary>The longest name the name box of the row takes; 0 means no limit.</summary>
    public int NameMaxLength { get; set; }

    public bool ArchivesOnDelete { get; init; }
    public bool ShowDelete  => !IsArchived && !ArchivesOnDelete;
    public bool ShowArchive => !IsArchived && ArchivesOnDelete;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    [ObservableProperty]
    public partial string PendingName { get; set; } = string.Empty;

    /// <summary>The error of renaming this row, shown under its name box.</summary>
    [ObservableProperty]
    public partial string? EditError { get; set; }

    public ICommand? StartEditCommand   { get; set; }
    public ICommand? ConfirmEditCommand { get; set; }
    public ICommand? CancelEditCommand  { get; set; }
    public ICommand? DeleteCommand      { get; set; }
    public ICommand? UnarchiveCommand   { get; set; }

    public override string ToString() => Name;
}
