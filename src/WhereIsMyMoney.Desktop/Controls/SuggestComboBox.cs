using System;
using System.Linq;
using System.Reflection;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace WhereIsMyMoney.Desktop.Controls;

/// <summary>
/// Editable ComboBox that offers filtered suggestions while the user types. Arrow keys move through the
/// suggestions without changing the typed text; Enter commits the highlighted item. The view model filters
/// <see cref="ItemsControl.ItemsSource"/> when <see cref="EditedText"/> changes. Items must return their
/// display name from ToString().
/// </summary>
public class SuggestComboBox : ComboBox
{
    // Avalonia: changing SelectedIndex of an editable ComboBox synchronously overwrites Text with the name of the item
    // (UpdateInputTextFromSelection), which cuts the cursor and spoils the text that the user typed.
    // While the private field _skipNextTextChanged is on, this update is skipped, so during
    // the navigation with the arrows we set it to true around the change of SelectedIndex.
    // Risk: the field is private. If Avalonia renames it, the reflection returns null,
    // and the navigation with the arrows changes the text in the box again and moves the cursor.
    // Fix: read the new name of the field from the sources of Avalonia
    // (GitHub: src/Avalonia.Controls/ComboBox.cs) and update the string below.
    private static readonly FieldInfo? SkipNextTextChangedField =
        typeof(ComboBox).GetField("_skipNextTextChanged", BindingFlags.NonPublic | BindingFlags.Instance);

    public static readonly StyledProperty<string> EditedTextProperty =
        AvaloniaProperty.Register<SuggestComboBox, string>(
            nameof(EditedText), string.Empty, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> IsKeyboardNavigatingProperty =
        AvaloniaProperty.Register<SuggestComboBox, bool>(nameof(IsKeyboardNavigating));

    public static readonly StyledProperty<bool> IsSuggestionsOpenProperty =
        AvaloniaProperty.Register<SuggestComboBox, bool>(
            nameof(IsSuggestionsOpen), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<ICommand?> ResetFilterCommandProperty =
        AvaloniaProperty.Register<SuggestComboBox, ICommand?>(nameof(ResetFilterCommand));

    public static readonly StyledProperty<ICommand?> CommitCommandProperty =
        AvaloniaProperty.Register<SuggestComboBox, ICommand?>(nameof(CommitCommand));

    /// <summary>The text typed (or committed) by the user; bind it two-way to the view model.</summary>
    public string EditedText
    {
        get => GetValue(EditedTextProperty);
        set => SetValue(EditedTextProperty, value);
    }

    /// <summary>True while arrow keys move the highlight; the view model must not filter then.</summary>
    public bool IsKeyboardNavigating
    {
        get => GetValue(IsKeyboardNavigatingProperty);
        set => SetValue(IsKeyboardNavigatingProperty, value);
    }

    /// <summary>
    /// True while the list is open. It turns false one dispatcher turn after the list closes, so the Esc
    /// key press that closed the list is not also treated as "close the dialog". Setting it to false from
    /// the view model closes the list.
    /// </summary>
    public bool IsSuggestionsOpen
    {
        get => GetValue(IsSuggestionsOpenProperty);
        set => SetValue(IsSuggestionsOpenProperty, value);
    }

    /// <summary>Executed when the list opens with an empty or already committed value, to show every item.</summary>
    public ICommand? ResetFilterCommand
    {
        get => GetValue(ResetFilterCommandProperty);
        set => SetValue(ResetFilterCommandProperty, value);
    }

    /// <summary>
    /// Executed when the user commits the field: Enter (with the list open or closed; then Enter is handled
    /// here) or choosing an item with the mouse. Arrow-key previews and values set from code do not commit.
    /// Without a command the control behaves as a plain suggestion box.
    /// </summary>
    public ICommand? CommitCommand
    {
        get => GetValue(CommitCommandProperty);
        set => SetValue(CommitCommandProperty, value);
    }

    // Arrow keys only preview items: the text and the committed selection are saved here and restored
    // when the list closes without Enter or a mouse click.
    private string?  _navigationSavedText;
    private object?  _navigationSavedItem;
    private bool     _suppressAutoOpen;
    private bool     _handlingTextChange;
    private TextBox? _inputTextBox;

    protected override Type StyleKeyOverride => typeof(ComboBox);

    public SuggestComboBox()
    {
        AddHandler(KeyDownEvent, OnTunnelKeyDown, RoutingStrategies.Tunnel);
        DropDownOpened += OnDropDownOpenedCore;
        DropDownClosed += OnDropDownClosedCore;
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        if (e.NameScope.Find<Popup>("PART_Popup") is { } popup)
            popup.OverlayDismissEventPassThrough = true;

        if (_inputTextBox is not null)
            _inputTextBox.GotFocus -= OnInputGotFocus;
        _inputTextBox = e.NameScope.Find<TextBox>("PART_EditableTextBox")
                        ?? this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
        if (_inputTextBox is not null)
            _inputTextBox.GotFocus += OnInputGotFocus;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == TextProperty)
        {
            var wasHandling = _handlingTextChange;
            _handlingTextChange = true;
            try { base.OnPropertyChanged(change); }
            finally { _handlingTextChange = wasHandling; }
        }
        else
        {
            base.OnPropertyChanged(change);
        }

        if (change.Property == TextProperty)
        {
            if (!IsKeyboardNavigating)
                EditedText = change.NewValue as string ?? string.Empty;
        }
        else if (change.Property == EditedTextProperty)
        {
            OnEditedTextChanged(change.NewValue as string ?? string.Empty);
        }
        else if (change.Property == IsSuggestionsOpenProperty && change.NewValue is false && IsDropDownOpen)
        {
            IsDropDownOpen = false;
        }
        else if (change.Property == SelectedItemProperty && _navigationSavedText is not null && !IsKeyboardNavigating)
        {
            // An item was chosen with the mouse during a preview: that choice is a commit.
            EndPreview();
            RaiseCommitAfterSelection(change.NewValue);
        }
        else if (change.Property == SelectedItemProperty && !IsKeyboardNavigating)
        {
            RaiseCommitAfterSelection(change.NewValue);
        }
    }

    private void RaiseCommitAfterSelection(object? picked)
    {
        if (picked is null || CommitCommand is null) return;

        // Typing the full name of an item makes Avalonia select that item while the text change is being
        // handled. That is not a pick by the user.
        if (_handlingTextChange) return;

        // Posted so the text of the chosen item has reached the view model before it reads the field.
        Dispatcher.UIThread.Post(() => CommitCommand?.Execute(null));
    }

    private void BeginPreview()
    {
        if (_navigationSavedText is not null) return;
        _navigationSavedText = EditedText;
        _navigationSavedItem = SelectedItem;
    }

    private void EndPreview()
    {
        _navigationSavedText = null;
        _navigationSavedItem = null;
    }

    private void OnEditedTextChanged(string text)
    {
        if (IsKeyboardNavigating) return;

        var suppressAutoOpen = _suppressAutoOpen;
        // The view model filters ItemsSource in a posted job queued while EditedText propagates to it;
        // a second hop guarantees this check sees the filtered list.
        Dispatcher.UIThread.Post(() => Dispatcher.UIThread.Post(() => SyncListWithText(text, suppressAutoOpen)));
    }

    private void SyncListWithText(string text, bool suppressAutoOpen)
    {
        // This runs a few dispatcher turns after the text changed. If the text is another one by now (a picked entry was
        // committed and the field cleared in the meantime), the text is stale: acting on it would open the list again.
        if (!string.Equals(text, EditedText, StringComparison.Ordinal)) return;

        if (IsCommitted(text)) return;

        if (ItemCount == 0)
        {
            if (IsDropDownOpen) IsDropDownOpen = false;
            return;
        }

        if (!suppressAutoOpen && !IsDropDownOpen && text.Length > 0)
            IsDropDownOpen = true;
    }

    private bool IsCommitted(string text) =>
        SelectedItem is { } selected && string.Equals(text, selected.ToString(), StringComparison.Ordinal);

    private void OnDropDownOpenedCore(object? sender, EventArgs e)
    {
        IsSuggestionsOpen = true;

        if (string.IsNullOrEmpty(EditedText) || IsCommitted(EditedText))
            ResetFilterCommand?.Execute(null);
    }

    private void OnDropDownClosedCore(object? sender, EventArgs e)
    {
        var savedText = _navigationSavedText;
        var savedItem = _navigationSavedItem;
        EndPreview();

        // After the popup closes, the ComboBox does Focus() + SelectAll() and only then raises this event.
        Dispatcher.UIThread.Post(CollapseSelection);

        Dispatcher.UIThread.Post(() =>
        {
            IsSuggestionsOpen = false;

            if (savedText is not null)
            {
                _suppressAutoOpen    = true;
                IsKeyboardNavigating = true;
                SkipNextTextChangedField?.SetValue(this, true);
                try { SelectedItem = savedItem; }
                finally { SkipNextTextChangedField?.SetValue(this, false); }
                EditedText           = savedText;
                IsKeyboardNavigating = false;
                Dispatcher.UIThread.Post(() => _suppressAutoOpen = false);
            }
        });
    }

    private void OnInputGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        var len = tb.Text?.Length ?? 0;
        tb.SelectionStart = len;
        tb.SelectionEnd   = len;
        Dispatcher.UIThread.Post(() =>
        {
            len = tb.Text?.Length ?? 0;
            tb.SelectionStart = len;
            tb.SelectionEnd   = len;
        });
    }

    private void CollapseSelection()
    {
        if (_inputTextBox is not { } tb) return;
        var len = tb.Text?.Length ?? 0;
        tb.SelectionStart = len;
        tb.SelectionEnd   = len;
    }

    private void OnTunnelKeyDown(object? sender, KeyEventArgs e)
    {
        if (!IsKeyboardFocusWithin) return;

        if (!IsDropDownOpen)
        {
            if (e.Key is Key.Down or Key.Up)
            {
                BeginPreview();
                IsDropDownOpen = true;
                e.Handled = true;
            }
            else if (e.Key == Key.Return && CommitCommand is { } commit)
            {
                commit.Execute(null);
                e.Handled = true;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
            {
                var next = SelectedIndex < 0 ? 0 : SelectedIndex + 1;
                HighlightWithoutChangingText(next < ItemCount ? next : null);
                e.Handled = true;
                break;
            }
            case Key.Up:
            {
                HighlightWithoutChangingText(SelectedIndex > 0 ? SelectedIndex - 1 : null);
                e.Handled = true;
                break;
            }
            case Key.Return:
            {
                EndPreview();
                if (SelectedItem is { } selected)
                {
                    IsKeyboardNavigating = true;
                    EditedText           = selected.ToString() ?? string.Empty;
                    IsKeyboardNavigating = false;
                }
                IsDropDownOpen = false;
                CommitCommand?.Execute(null);
                e.Handled = true;
                break;
            }
        }
    }

    private void HighlightWithoutChangingText(int? index)
    {
        BeginPreview();
        IsKeyboardNavigating = true;
        SkipNextTextChangedField?.SetValue(this, true);
        try { if (index.HasValue) SelectedIndex = index.Value; }
        finally { SkipNextTextChangedField?.SetValue(this, false); }
        IsKeyboardNavigating = false;
    }
}
