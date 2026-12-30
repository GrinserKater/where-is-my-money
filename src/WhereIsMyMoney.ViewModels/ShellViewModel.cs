using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.ViewModels;

/// <summary>A screen that has something to close before the app goes back: an open sheet, a dialog.</summary>
public interface IBackHandler
{
    /// <summary>Closes what is open and says so; false when there is nothing to close.</summary>
    bool TryGoBack();
}

/// <summary>
/// The screens of the app, one over the other: the one on top is shown, and "back" (the gesture or the button of the system) closes what is
/// open on it, then goes one screen down. On the first screen it does nothing, so the system can leave the app.
/// </summary>
public sealed partial class ShellViewModel : ViewModelBase
{
    private readonly Stack<ViewModelBase> _screens = new();

    public ShellViewModel(ViewModelBase first)
    {
        _screens.Push(first);
        Current = first;
    }

    /// <summary>The screen that is shown.</summary>
    [ObservableProperty]
    public partial ViewModelBase Current { get; private set; }

    /// <summary>How many screens there are, the first one included.</summary>
    public int Depth => _screens.Count;

    /// <summary>Shows a screen over the current one.</summary>
    public void Push(ViewModelBase screen)
    {
        _screens.Push(screen);
        Current = screen;
        OnPropertyChanged(nameof(Depth));
    }

    /// <summary>Takes the screen on top off, unless it is the only one; the screen below is shown again.</summary>
    public bool Pop()
    {
        if (_screens.Count <= 1)
            return false;

        var closed = _screens.Pop();
        Current = _screens.Peek();
        OnPropertyChanged(nameof(Depth));
        (closed as IDisposable)?.Dispose();
        return true;
    }

    /// <summary>"Back" of the system: false when the app has nothing to go back to, and the system may leave it.</summary>
    public bool GoBack() => (Current is IBackHandler handler && handler.TryGoBack()) || Pop();
}
