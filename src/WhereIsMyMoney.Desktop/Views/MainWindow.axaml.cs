using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace WhereIsMyMoney.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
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
}
