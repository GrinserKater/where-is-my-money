using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        DataContextChanged += OnDataContextChanged;
        Activated += (_, _) => PlaceFocus();
    }

    /// <summary>Cmd+F (macOS) / Ctrl+F: jumps to the search box of the transaction list. While a dialog is open the main layout is disabled, so nothing happens.</summary>
    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.F || (e.KeyModifiers != KeyModifiers.Control && e.KeyModifiers != KeyModifiers.Meta))
            return;
        var list = this.GetVisualDescendants().OfType<TransactionListView>().FirstOrDefault();
        if (list?.FocusSearch() == true)
            e.Handled = true;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = DataContext as MainViewModel;
        if (_viewModel is not null)
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.ActiveOverlay))
            return;

        // The dialog is often opened by an item of a context menu, and that menu is still closing: place the focus afterwards.
        Dispatcher.UIThread.Post(PlaceFocus, DispatcherPriority.Background);
    }

    /// <summary>
    /// A key goes to the element that has the focus, and the key bindings of the window (Escape, Cmd+Z) are found through its
    /// parents. After a choice in a context menu the focus stays in the closed menu, so Escape did not reach the window until the
    /// user clicked into the dialog. An open dialog therefore takes the focus into itself (its first text field, or the dialog
    /// itself when it has none), unless it has already put the focus somewhere inside. When the dialog closes, Avalonia clears
    /// the focus of the removed element, so nothing is left to do then.
    /// </summary>
    private void PlaceFocus()
    {
        if (_viewModel?.ActiveOverlay is null)
            return;

        if (FocusManager?.GetFocusedElement() is Visual focused && OverlayHost.IsVisualAncestorOf(focused))
            return;

        // Focus() fails for a field that is hidden or disabled, and then the next one is tried.
        if (OverlayHost.GetVisualDescendants().OfType<TextBox>().Any(field => field.Focus()))
            return;

        OverlayHost.Focus();
    }
}
