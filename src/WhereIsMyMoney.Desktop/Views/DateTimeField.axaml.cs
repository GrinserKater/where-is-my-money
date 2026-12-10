using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace WhereIsMyMoney.Desktop.Views;

/// <summary>
/// A date with a 24h time, as in the Add/Edit transaction dialog. With <see cref="AllowEmptyTime"/> the time may be left
/// unset (<see cref="HasTime"/> false, shown as "--:--"): the date then stands for the whole day. With
/// <see cref="CanClearDate"/> a button clears the date.
/// </summary>
public partial class DateTimeField : UserControl
{
    public static readonly StyledProperty<DateTime?> SelectedDateProperty =
        AvaloniaProperty.Register<DateTimeField, DateTime?>(nameof(SelectedDate), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> HourProperty =
        AvaloniaProperty.Register<DateTimeField, int>(nameof(Hour), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<int> MinuteProperty =
        AvaloniaProperty.Register<DateTimeField, int>(nameof(Minute), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> HasTimeProperty =
        AvaloniaProperty.Register<DateTimeField, bool>(nameof(HasTime), defaultValue: true, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> AllowEmptyTimeProperty =
        AvaloniaProperty.Register<DateTimeField, bool>(nameof(AllowEmptyTime));

    public static readonly StyledProperty<bool> CanClearDateProperty =
        AvaloniaProperty.Register<DateTimeField, bool>(nameof(CanClearDate));

    private bool _updating;
    private TextBox? _dateBox;   // the text box inside the date picker

    public DateTime? SelectedDate { get => GetValue(SelectedDateProperty); set => SetValue(SelectedDateProperty, value); }
    public int  Hour              { get => GetValue(HourProperty);         set => SetValue(HourProperty, value); }
    public int  Minute            { get => GetValue(MinuteProperty);       set => SetValue(MinuteProperty, value); }

    /// <summary>False while the time is unset ("--:--"); only possible with <see cref="AllowEmptyTime"/>.</summary>
    public bool HasTime           { get => GetValue(HasTimeProperty);      set => SetValue(HasTimeProperty, value); }

    public bool AllowEmptyTime    { get => GetValue(AllowEmptyTimeProperty); set => SetValue(AllowEmptyTimeProperty, value); }
    public bool CanClearDate      { get => GetValue(CanClearDateProperty);   set => SetValue(CanClearDateProperty, value); }

    /// <summary>The format the date is shown in (<c>CustomDateFormatString</c> of the date picker) and the only one that is taken over while typing.</summary>
    private const string DateFormat = "dd.MM.yyyy";

    public DateTimeField()
    {
        InitializeComponent();
        ShowValues();
        DatePicker.TemplateApplied += DatePicker_TemplateApplied;
    }

    /// <summary>
    /// The text box inside the date picker is the one to listen to: the <c>Text</c> of the picker itself is no mirror of what is
    /// typed (while the user types the picker sets it to an empty text at once).
    /// </summary>
    private void DatePicker_TemplateApplied(object? sender, TemplateAppliedEventArgs e)
    {
        if (e.NameScope.Find<TextBox>("PART_TextBox") is not { } box)
            return;

        _dateBox = box;
        box.PropertyChanged += DateBox_PropertyChanged;
        // Tunnelling: the text box takes a text input itself, so a handler of the bubbling phase would come too late.
        box.AddHandler(InputElement.TextInputEvent, DateBox_TextInput, RoutingStrategies.Tunnel);
        UpdateClearButton();
    }

    /// <summary>
    /// A control character is no part of a date. On macOS the Tab key that moves the focus into the date box is followed by a text
    /// input with the Tab character, which reached the box (the date in it was selected) and replaced the date, so that the date typed
    /// afterwards was joined to it, was taken for no date and was thrown away when the box lost the focus (#75).
    /// </summary>
    private static void DateBox_TextInput(object? sender, TextInputEventArgs e)
    {
        if (e.Text is { } text && text.Any(char.IsControl))
            e.Handled = true;
    }

    private void DateBox_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty)
            return;

        UpdateClearButton();

        // The picker also changes the text itself (when its template is built, when its date changes): only what the user types counts.
        if (sender is TextBox { IsFocused: true })
            TakeOverTypedDate(e.GetNewValue<string?>());
    }

    /// <summary>
    /// The date picker turns the typed text into a date only on Enter and when it loses the focus. A complete valid date is
    /// taken over at once, so that whatever depends on it (the Save button, the filters) reacts while the user types. A text
    /// that is not (yet) such a date changes nothing and is not touched; an empty text clears the date where that is allowed.
    /// </summary>
    private void TakeOverTypedDate(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            if (CanClearDate && SelectedDate is not null)
                SelectedDate = null;
            return;
        }

        if (!DateTime.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return;

        if (SelectedDate?.Date != date)
            SelectedDate = date;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SelectedDateProperty || change.Property == HourProperty || change.Property == MinuteProperty
            || change.Property == HasTimeProperty || change.Property == AllowEmptyTimeProperty || change.Property == CanClearDateProperty)
            ShowValues();
    }

    /// <summary>Shows the properties in the inner controls without feeding the change back.</summary>
    private void ShowValues()
    {
        if (DatePicker is null) return;   // the template is not built yet

        _updating = true;
        try
        {
            DatePicker.SelectedDate = SelectedDate;
            HourBox.Value           = HasTime ? Hour : null;
            MinuteBox.Value         = HasTime ? Minute : null;

            // The clear button has a column of its own from the start (when it can ever appear), so nothing moves when it shows.
            LayoutGrid.ColumnDefinitions[5].Width = new GridLength(CanClearDate || AllowEmptyTime ? 32 : 0);
            UpdateClearButton();
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>
    /// The clear button is there as soon as there is something to clear: a date or any text in the date box (also an incomplete
    /// one, which is no date yet), or a time that may be emptied.
    /// </summary>
    private void UpdateClearButton()
    {
        if (ClearButton is null) return;   // the template is not built yet

        var hasText  = !string.IsNullOrEmpty(_dateBox?.Text);
        var canClear = (CanClearDate && (SelectedDate is not null || hasText)) || (AllowEmptyTime && HasTime);
        ClearButton.Opacity          = canClear ? 1 : 0;
        ClearButton.IsHitTestVisible = canClear;
        ClearButton.Focusable        = canClear;
    }

    private void DatePicker_SelectedDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_updating)
            SelectedDate = DatePicker.SelectedDate;
    }

    private void HourBox_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_updating) return;
        if (e.NewValue is not { } value) { ClearedByUser(); return; }

        var wasEmpty = !HasTime;
        Hour = (int)value;
        if (wasEmpty) { Minute = 0; HasTime = true; }
    }

    private void MinuteBox_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (_updating) return;
        if (e.NewValue is not { } value) { ClearedByUser(); return; }

        var wasEmpty = !HasTime;
        Minute = (int)value;
        if (wasEmpty) { Hour = 0; HasTime = true; }
    }

    /// <summary>A number box was emptied: the time becomes unset, or (when it must have one) comes back.</summary>
    private void ClearedByUser()
    {
        if (AllowEmptyTime) HasTime = false;
        else ShowValues();
    }

    private void HourUp_Click(object? sender, RoutedEventArgs e)     => Step(hourDelta: 1);
    private void HourDown_Click(object? sender, RoutedEventArgs e)   => Step(hourDelta: -1);
    private void MinuteUp_Click(object? sender, RoutedEventArgs e)   => Step(minuteDelta: 1);
    private void MinuteDown_Click(object? sender, RoutedEventArgs e) => Step(minuteDelta: -1);

    /// <summary>The arrows wrap around (23 → 0, 59 → 0); on an unset time they set it to 00:00.</summary>
    private void Step(int hourDelta = 0, int minuteDelta = 0)
    {
        if (!HasTime)
        {
            Hour = 0;
            Minute = 0;
            HasTime = true;
            return;
        }
        Hour   = ((Hour + hourDelta) % 24 + 24) % 24;
        Minute = ((Minute + minuteDelta) % 60 + 60) % 60;
    }

    /// <summary>Empties what may be emptied: the date (<see cref="CanClearDate"/>) and the time (<see cref="AllowEmptyTime"/>).</summary>
    private void Clear_Click(object? sender, RoutedEventArgs e)
    {
        if (CanClearDate)
        {
            SelectedDate = null;
            if (_dateBox is not null) _dateBox.Text = string.Empty;   // an incomplete text is no date, so clearing the date leaves it
        }
        if (AllowEmptyTime) HasTime = false;
    }
}
