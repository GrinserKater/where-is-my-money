using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android.Views;

public partial class AccountListView : UserControl
{
    public AccountListView()
    {
        InitializeComponent();
    }

    /// <summary>A long press on a row opens the sheet of actions of its account.</summary>
    private void OnRowHolding(object? sender, HoldingRoutedEventArgs e)
    {
        if (e.HoldingState == HoldingState.Started)
            OpenActions(sender);
    }

    /// <summary>A right click does the same (a mouse has no long press; it is how the app is tried on a computer).</summary>
    private void OnRowRightTapped(object? sender, TappedEventArgs e) => OpenActions(sender);

    private void OpenActions(object? row)
    {
        if (DataContext is AccountListViewModel list && (row as Control)?.DataContext is AccountListItem item)
            list.OpenActionsCommand.Execute(item);
    }

    private void OnScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is AccountListViewModel list)
            list.CloseActionsCommand.Execute(null);
    }
}
