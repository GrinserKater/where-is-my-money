using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>What the shared management view binds to, independent of the item type.</summary>
public interface IArchivableListViewModel
{
    string Title           { get; }
    string AddButtonText   { get; }
    string EmptyText       { get; }
    string NamePlaceholder { get; }

    IEnumerable<ArchivableRowViewModel> Rows { get; }

    bool    IsEmpty  { get; }
    bool    IsAdding { get; }
    string? Error    { get; }

    /// <summary>The error of adding a name, shown under the name box of the add form.</summary>
    string? AddFormError { get; }

    /// <summary>An error that belongs to no field (deleting, restoring), shown on the line under the list.</summary>
    string? ListError    { get; }

    /// <summary>The longest name the name boxes take; 0 means no limit.</summary>
    int     NameMaxLength { get; }
    string  NewName  { get; set; }

    IRelayCommand      StartAddCommand   { get; }
    IRelayCommand      CancelAddCommand  { get; }
    IAsyncRelayCommand ConfirmAddCommand { get; }
    IRelayCommand      CloseCommand      { get; }
}
