using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace WhereIsMyMoney.Android.Views;

/// <summary>
/// Keeps a screen above the on-screen keyboard. Android does not make the app smaller when the keyboard opens: it covers the bottom of the
/// screen, and Avalonia only says how much of it is covered. While the keyboard is open the bottom margin of the <c>content</c> is as high as
/// the part of the screen that the keyboard covers, so that the screen (a form in a scroll viewer) is shorter, and the field that has the focus is
/// scrolled into view.
/// </summary>
internal sealed class KeyboardInset
{
    private readonly Control _screen;
    private readonly Control _content;
    private TopLevel?        _topLevel;
    private IInputPane?      _pane;

    /// <param name="screen">The whole screen: it keeps its size, and the keyboard is measured against its bottom edge.</param>
    /// <param name="content">What gets the bottom margin: the content of the screen.</param>
    public KeyboardInset(Control screen, Control content)
    {
        _screen  = screen;
        _content = content;
    }

    public void Attach()
    {
        Detach();
        _topLevel = TopLevel.GetTopLevel(_screen);
        _pane     = _topLevel?.InputPane;
        if (_pane is not null)
        {
            _pane.StateChanged += OnStateChanged;
            Apply();
        }
    }

    public void Detach()
    {
        if (_pane is not null)
            _pane.StateChanged -= OnStateChanged;
        _pane     = null;
        _topLevel = null;
        _content.Margin = new Thickness(_content.Margin.Left, _content.Margin.Top, _content.Margin.Right, 0);
    }

    private void OnStateChanged(object? sender, InputPaneStateEventArgs e) => Dispatcher.UIThread.Post(Apply);

    private void Apply()
    {
        if (_pane is null || _topLevel is null)
            return;

        var covered = 0.0;
        if (_pane.State == InputPaneState.Open && _screen.TranslatePoint(new Point(0, _screen.Bounds.Height), _topLevel) is { } bottom)
            covered = Math.Max(0, bottom.Y - _pane.OccludedRect.Top);

        _content.Margin = new Thickness(_content.Margin.Left, _content.Margin.Top, _content.Margin.Right, covered);

        // the field that is typed in must stay in view, now that the screen is shorter
        if (covered > 0)
            Dispatcher.UIThread.Post(() => (_topLevel?.FocusManager?.GetFocusedElement() as Control)?.BringIntoView(), DispatcherPriority.Background);
    }
}
