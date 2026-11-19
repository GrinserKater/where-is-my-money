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
    string  NewName  { get; set; }

    IRelayCommand      StartAddCommand   { get; }
    IRelayCommand      CancelAddCommand  { get; }
    IAsyncRelayCommand ConfirmAddCommand { get; }
    IRelayCommand      CloseCommand      { get; }
}
