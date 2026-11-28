using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.Views;

public partial class TransactionListView : UserControl
{
    public TransactionListView()
    {
        InitializeComponent();
        SearchBox.KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = new RelayCommand(ReleaseSearchFocus) });
    }

    /// <summary>Puts the cursor in the search box (Cmd/Ctrl+F) and selects what is typed there.</summary>
    public bool FocusSearch()
    {
        if (!SearchBox.IsEffectivelyVisible || !SearchBox.IsEffectivelyEnabled) return false;

        SearchBox.Focus();
        SearchBox.SelectAll();
        return true;
    }

    /// <summary>
    /// Escape in the search box lets go of the focus (the text and the filter stay). It has to be a key binding of the box
    /// itself: the bindings are looked up from the focused element upwards, and the Escape of the window would come first.
    /// The focus goes to the closest element around that can take it, so the keyboard shortcuts of the window keep working.
    /// </summary>
    private void ReleaseSearchFocus()
    {
        SearchBox.GetVisualAncestors().OfType<InputElement>()
            .FirstOrDefault(a => a.Focusable && a.IsEffectivelyEnabled && a.IsEffectivelyVisible)?
            .Focus();
    }

    private void OnMenuButtonClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var border = btn.FindAncestorOfType<Border>();
        while (border is { ContextMenu: null })
            border = border.FindAncestorOfType<Border>();
        if (border?.ContextMenu is { } cm)
        {
            cm.Open(border);
            e.Handled = true;
        }
    }
}
