using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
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

    public DateTime? SelectedDate { get => GetValue(SelectedDateProperty); set => SetValue(SelectedDateProperty, value); }
    public int  Hour              { get => GetValue(HourProperty);         set => SetValue(HourProperty, value); }
    public int  Minute            { get => GetValue(MinuteProperty);       set => SetValue(MinuteProperty, value); }

    /// <summary>False while the time is unset ("--:--"); only possible with <see cref="AllowEmptyTime"/>.</summary>
    public bool HasTime           { get => GetValue(HasTimeProperty);      set => SetValue(HasTimeProperty, value); }

    public bool AllowEmptyTime    { get => GetValue(AllowEmptyTimeProperty); set => SetValue(AllowEmptyTimeProperty, value); }
    public bool CanClearDate      { get => GetValue(CanClearDateProperty);   set => SetValue(CanClearDateProperty, value); }

    public DateTimeField()
    {
        InitializeComponent();
        ShowValues();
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
            var canClear = (CanClearDate && SelectedDate is not null) || (AllowEmptyTime && HasTime);
            ClearButton.Opacity          = canClear ? 1 : 0;
            ClearButton.IsHitTestVisible = canClear;
            ClearButton.Focusable        = canClear;
        }
        finally
        {
            _updating = false;
        }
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
        if (CanClearDate) SelectedDate = null;
        if (AllowEmptyTime) HasTime = false;
    }
}
