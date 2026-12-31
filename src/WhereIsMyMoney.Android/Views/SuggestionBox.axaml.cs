using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using WhereIsMyMoney.ViewModels;

namespace WhereIsMyMoney.Android.Views;

/// <summary>
/// A text box that offers the entries that match what is typed (a category, a payee, a tag). The list is open while the box has the focus
/// and has something to offer; a tap on an entry picks it. Its data context is a <see cref="SuggestionFieldViewModel"/>.
/// </summary>
public partial class SuggestionBox : UserControl
{
    /// <summary>How many entries are offered at once: a long list is filtered by typing, and a phone should not build hundreds of rows.</summary>
    private const int MaxShown = 8;

    public static readonly StyledProperty<string?> PlaceholderProperty = AvaloniaProperty.Register<SuggestionBox, string?>(nameof(Placeholder));

    private readonly ObservableCollection<SuggestionItem> _shown = [];

    private SuggestionFieldViewModel? _field;
    private bool _focused;

    /// <summary>The list is open for an empty box as well (the box was just tapped); typing alone opens it otherwise.</summary>
    private bool _showAll;

    /// <summary>A finger is on the list: the box loses the focus to it (or may), and must not close the list under the finger.</summary>
    private bool _pressingList;

    private bool _refreshPending;

    public SuggestionBox()
    {
        InitializeComponent();
        ShownList.ItemsSource = _shown;
        DataContextChanged += OnDataContextChanged;
        ListBorder.AddHandler(PointerPressedEvent, OnListPressed, RoutingStrategies.Tunnel);
        ListBorder.AddHandler(PointerReleasedEvent, OnListReleased, RoutingStrategies.Bubble | RoutingStrategies.Tunnel, handledEventsToo: true);
        ListBorder.AddHandler(PointerCaptureLostEvent, OnListReleased, RoutingStrategies.Bubble);
        InputBox.AddHandler(PointerPressedEvent, OnInputPressed, RoutingStrategies.Tunnel);
    }

    /// <summary>The text of the empty box.</summary>
    public string? Placeholder
    {
        get => GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <summary>An entry was picked from the list (it is the selected entry of the field now).</summary>
    public event EventHandler<SuggestionItem>? Picked;

    /// <summary>Enter was pressed in the box.</summary>
    public event EventHandler? Submitted;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PlaceholderProperty)
            InputBox.PlaceholderText = change.GetNewValue<string?>();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_field is not null)
        {
            _field.PropertyChanged -= OnFieldChanged;
            _field.Items.CollectionChanged -= OnItemsChanged;
        }

        _field = DataContext as SuggestionFieldViewModel;
        if (_field is not null)
        {
            _field.PropertyChanged += OnFieldChanged;
            _field.Items.CollectionChanged += OnItemsChanged;
        }

        ScheduleRefresh();
    }

    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e) => ScheduleRefresh();

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleRefresh();

    /// <summary>Filtering a long list changes it many times in a row: the list is built once, after them.</summary>
    private void ScheduleRefresh()
    {
        if (_refreshPending)
            return;

        _refreshPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshPending = false;
            Refresh();
        });
    }

    private void Refresh()
    {
        _shown.Clear();
        if (_field is not null && _focused && _field.SelectedItem is null && (_showAll || !string.IsNullOrWhiteSpace(_field.Text)))
        {
            foreach (var item in _field.Items.Take(MaxShown))
                _shown.Add(item);
        }

        ListBorder.IsVisible = _shown.Count > 0;
    }

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        _focused = true;
        _showAll = true;
        ScheduleRefresh();
    }

    private void OnLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_pressingList)
            return;

        _focused = false;
        _showAll = false;
        ScheduleRefresh();
    }

    private void OnInputPressed(object? sender, PointerPressedEventArgs e)
    {
        _showAll = true;
        ScheduleRefresh();
    }

    private void OnListPressed(object? sender, PointerPressedEventArgs e) => _pressingList = true;

    /// <summary>The finger left the list: when the box lost the focus to it, the box gets it back (the keyboard stays), so the list stays open.</summary>
    private void OnListReleased(object? sender, RoutedEventArgs e)
    {
        if (!_pressingList)
            return;

        _pressingList = false;
        if (!InputBox.IsFocused && _field?.SelectedItem is null)
            InputBox.Focus();
    }

    private void OnItemTapped(object? sender, TappedEventArgs e)
    {
        if (_field is null || (sender as Control)?.DataContext is not SuggestionItem item)
            return;

        _showAll = false;
        _field.Select(item);
        Picked?.Invoke(this, item);
        ScheduleRefresh();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        Submitted?.Invoke(this, EventArgs.Empty);
    }
}
