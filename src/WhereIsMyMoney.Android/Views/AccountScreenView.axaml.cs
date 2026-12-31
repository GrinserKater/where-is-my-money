using Avalonia.Controls;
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

    /// <summary>While the list is scrolled near its end, the next page is asked for.</summary>
    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroll || DataContext is not AccountScreenViewModel screen)
            return;

        if (scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - AheadOfTheEnd)
            screen.LoadMoreIfNeeded();
    }
}
