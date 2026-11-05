using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace WhereIsMyMoney.Desktop.Views;

public partial class TransactionListView : UserControl
{
    public TransactionListView()
    {
        InitializeComponent();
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
