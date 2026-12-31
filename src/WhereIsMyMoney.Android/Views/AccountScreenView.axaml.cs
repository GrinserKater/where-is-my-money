using Avalonia.Controls;
using Avalonia.Input;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android.Views;

public partial class AccountScreenView : UserControl
{
    /// <summary>How far from the end of the list (in pixels) the next page is asked for: before the user reaches the last row.</summary>
    private const double AheadOfTheEnd = 600;

    public AccountScreenView()
    {
        InitializeComponent();
    }

    /// <summary>A tap on a row opens the form of its transaction (a transfer, a balance adjustment and a foreign amount open nothing yet).</summary>
    private void OnRowTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is AccountScreenViewModel screen && (sender as Control)?.DataContext is TransactionListItem row
            && screen.OpenCommand.CanExecute(row))
            screen.OpenCommand.Execute(row);
    }

    /// <summary>While the list is scrolled near its end, the next page is asked for.</summary>
    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroll || DataContext is not AccountScreenViewModel screen)
            return;

        if (scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - AheadOfTheEnd)
            screen.LoadMoreIfNeeded();
    }
}
