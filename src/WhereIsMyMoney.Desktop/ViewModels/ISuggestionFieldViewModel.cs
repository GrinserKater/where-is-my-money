using System.Collections;
using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>What the shared suggestion field view binds to, independent of the item type.</summary>
public interface ISuggestionFieldViewModel : INotifyPropertyChanged
{
    IEnumerable Items { get; }

    object? SelectedItem { get; set; }

    string Text { get; set; }

    bool IsKeyboardNavigating { get; set; }

    bool IsDropDownOpen { get; set; }

    bool HasInput { get; }

    bool IsTextArchived { get; }

    IRelayCommand ResetFilterCommand { get; }

    IRelayCommand ClearCommand { get; }
}
