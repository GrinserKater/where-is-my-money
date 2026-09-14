using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

public partial class AccountsView : UserControl
{
    // ── Drag state ──────────────────────────────────────────────────────────
    private AccountRowViewModel?   _dragItem;
    private AccountGroupViewModel? _dragGroup;
    private int                    _dragOriginalIndex;
    private bool                   _dragging;
    private Point                  _dragStartPointer;

    private ItemsControl? _dragItemsControl;

    // Visual drag artifacts
    private Border? _ghost;
    private Border? _indicator;

    public AccountsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        AddHandler(PointerPressedEvent,  OnPointerPressed,  RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent,    OnPointerMoved,    RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel vm)
            vm.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(MainViewModel.IsAddingGroup) && vm.IsAddingGroup)
                    Dispatcher.UIThread.Post(() => NewGroupNameBox.Focus());
            };
    }

    // ────────────────────────────────────────────────────────────────────────
    // Pointer events
    // ────────────────────────────────────────────────────────────────────────

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is not Visual source) return;

        var handle = FindDragHandle(source);
        if (handle is null) return;

        if (handle.DataContext is not AccountRowViewModel row) return;

        var group = FindOwningGroup(row);
        if (group is null) return;

        _dragItem          = row;
        _dragGroup         = group;
        _dragOriginalIndex = group.Accounts.IndexOf(row);
        _dragStartPointer  = e.GetPosition(this);
        _dragging          = false;
        _dragItemsControl  = FindGroupItemsControl(group);

        e.Handled = true;
        e.Pointer.Capture(this);
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragItem is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            CancelDrag();
            return;
        }

        var pos = e.GetPosition(this);

        if (!_dragging)
        {
            if (Math.Abs(pos.Y - _dragStartPointer.Y) < 5) return;
            _dragging = true;
            this.Cursor = new Cursor(StandardCursorType.DragMove);
            CreateGhost(pos);
        }

        MoveGhost(pos);

        var bounds    = GetRowBounds();
        var dropIndex = CalcDropIndex(pos, bounds);
        PlaceIndicator(dropIndex, bounds);
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragItem is null) return;

        if (_dragging)
        {
            var pos       = e.GetPosition(this);
            var bounds    = GetRowBounds();
            var dropIndex = CalcDropIndex(pos, bounds);
            CommitDrop(dropIndex);
        }

        CancelDrag();
        e.Pointer.Capture(null);
    }

    // ────────────────────────────────────────────────────────────────────────
    // Ghost & indicator
    // ────────────────────────────────────────────────────────────────────────

    private void CreateGhost(Point pos)
    {
        if (_dragItem is null) return;

        var ghostWidth = AccountsScrollViewer.Bounds.Width - 16;

        _ghost = new Border
        {
            Background      = new SolidColorBrush(Color.Parse("#28FFFFFF")),
            BorderBrush     = new SolidColorBrush(Color.Parse("#7C6AF7")),
            BorderThickness = new Thickness(1),
            CornerRadius    = new CornerRadius(8),
            Padding         = new Thickness(28, 8, 8, 8),
            Opacity         = 0.9,
            Width           = ghostWidth,
            Child           = new TextBlock
            {
                Text       = _dragItem.Name,
                FontSize   = 13.5,
                Foreground = new SolidColorBrush(Color.Parse("#B8B8CC")),
            }
        };

        Canvas.SetLeft(_ghost, 8);
        Canvas.SetTop(_ghost, pos.Y - 21);
        DragOverlay.Children.Add(_ghost);

        _indicator = new Border
        {
            Height       = 2,
            Background   = new SolidColorBrush(Color.Parse("#7C6AF7")),
            CornerRadius = new CornerRadius(1),
            Width        = ghostWidth - 16,
            IsVisible    = false,
        };
        DragOverlay.Children.Add(_indicator);
    }

    private void MoveGhost(Point pos)
    {
        if (_ghost is null) return;
        Canvas.SetTop(_ghost, pos.Y - 21);
    }

    private void PlaceIndicator(int dropIndex, List<(double Top, double Bottom)> bounds)
    {
        if (_indicator is null || bounds.Count == 0) return;

        double? y = dropIndex switch
        {
            0                          => bounds[0].Top - 2,
            _ when dropIndex >= bounds.Count => bounds[^1].Bottom + 2,
            _                          => (bounds[dropIndex - 1].Bottom + bounds[dropIndex].Top) / 2.0
        };

        if (y.HasValue)
        {
            _indicator.IsVisible = true;
            Canvas.SetLeft(_indicator, 24);
            Canvas.SetTop(_indicator, y.Value);
        }
        else
        {
            _indicator.IsVisible = false;
        }
    }

    private void CancelDrag()
    {
        _dragging         = false;
        _dragItem         = null;
        _dragGroup        = null;
        _dragItemsControl = null;
        DragOverlay.Children.Clear();
        _ghost     = null;
        _indicator = null;
        this.Cursor = Cursor.Default;
    }

    // ────────────────────────────────────────────────────────────────────────
    // Drop logic
    // ────────────────────────────────────────────────────────────────────────

    private int CalcDropIndex(Point pos, List<(double Top, double Bottom)> bounds)
    {
        if (bounds.Count == 0) return _dragOriginalIndex;

        for (var i = 0; i < bounds.Count; i++)
        {
            var mid = (bounds[i].Top + bounds[i].Bottom) / 2.0;
            if (pos.Y < mid) return i;
        }
        return bounds.Count;
    }

    private void CommitDrop(int dropIndex)
    {
        if (_dragItem is null || _dragGroup is null) return;
        // Same slot or one below (no actual movement)
        if (dropIndex == _dragOriginalIndex || dropIndex == _dragOriginalIndex + 1) return;
        if (DataContext is not MainViewModel vm) return;

        var accounts = new List<AccountRowViewModel>(_dragGroup.Accounts);
        accounts.RemoveAt(_dragOriginalIndex);

        var insertAt = dropIndex > _dragOriginalIndex ? dropIndex - 1 : dropIndex;
        insertAt = Math.Clamp(insertAt, 0, accounts.Count);
        accounts.Insert(insertAt, _dragItem);

        // Update UI immediately for snappy feel
        _dragGroup.Accounts.Clear();
        foreach (var a in accounts)
            _dragGroup.Accounts.Add(a);

        _ = vm.ReorderGroupAccountsAsync(accounts);
    }

    // ────────────────────────────────────────────────────────────────────────
    // Visual tree helpers
    // ────────────────────────────────────────────────────────────────────────

    // Returns Top/Bottom of each row container in AccountsView coordinates.
    private List<(double Top, double Bottom)> GetRowBounds()
    {
        var result = new List<(double, double)>();
        if (_dragItemsControl is null) return result;

        var panel = _dragItemsControl.GetVisualDescendants().OfType<Panel>().FirstOrDefault();
        if (panel is null) return result;

        foreach (var child in panel.Children)
        {
            if (child is not Visual v) continue;
            var origin = v.TranslatePoint(new Point(0, 0), this);
            if (origin.HasValue)
                result.Add((origin.Value.Y, origin.Value.Y + v.Bounds.Height));
        }

        return result;
    }

    private static Border? FindDragHandle(Visual source)
    {
        var v = source;
        while (v is not null)
        {
            if (v is Border b && b.Name == "DragHandleArea") return b;
            v = v.GetVisualParent();
        }
        return null;
    }

    private AccountGroupViewModel? FindOwningGroup(AccountRowViewModel row)
    {
        if (DataContext is not MainViewModel vm) return null;
        foreach (var g in vm.Groups)
            if (g.Accounts.Contains(row)) return g;
        return null;
    }

    private ItemsControl? FindGroupItemsControl(AccountGroupViewModel group)
    {
        foreach (var ic in this.GetVisualDescendants().OfType<ItemsControl>())
        {
            if (ic.ItemsSource is ObservableCollection<AccountRowViewModel> coll
                && coll == group.Accounts)
                return ic;
        }
        return null;
    }
}
