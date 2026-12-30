using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace WhereIsMyMoney.Desktop.Views;

/// <summary>One transaction as a row of a list: the list of an account and the list of the transactions of a row of a report.</summary>
public partial class TransactionRowView : UserControl
{
    public static readonly StyledProperty<bool> ShowMenuProperty =
        AvaloniaProperty.Register<TransactionRowView, bool>(nameof(ShowMenu), true);

    /// <summary>Whether the row has the menu to edit and delete the transaction (a list that only shows transactions has none).</summary>
    public bool ShowMenu
    {
        get => GetValue(ShowMenuProperty);
        set => SetValue(ShowMenuProperty, value);
    }

    public TransactionRowView()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowMenuProperty && !ShowMenu)
            RowBorder.ContextMenu = null;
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
