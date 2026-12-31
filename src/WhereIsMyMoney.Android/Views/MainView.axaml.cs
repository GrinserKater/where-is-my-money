using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android.Views;

/// <summary>The one view of the app: it shows the screen on top of the stack, and gives "back" of the system to the stack.</summary>
public partial class MainView : UserControl
{
    private TopLevel? _topLevel;
    private readonly KeyboardInset _keyboard;

    public MainView()
    {
        InitializeComponent();

        // the keyboard covers the bottom of the screen: the screen that is shown is made shorter by as much
        _keyboard = new KeyboardInset(this, ScreenHost);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is not null)
            _topLevel.BackRequested += OnBackRequested;
        _keyboard.Attach();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _keyboard.Detach();
        if (_topLevel is not null)
            _topLevel.BackRequested -= OnBackRequested;
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>What is open is closed first, then a screen is left; on the first screen the system takes "back" (it leaves the app).</summary>
    private void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ShellViewModel shell && shell.GoBack())
            e.Handled = true;
    }
}
