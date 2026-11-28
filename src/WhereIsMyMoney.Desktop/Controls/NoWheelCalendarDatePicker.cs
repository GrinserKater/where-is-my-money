using Avalonia.Controls;
using Avalonia.Input;

namespace WhereIsMyMoney.Desktop.Controls;

/// <summary>
/// A <see cref="CalendarDatePicker"/> that does not react to the mouse wheel. The original moves the date by one day on
/// every wheel event (a touchpad sends many of them), so the date of a transaction could be changed by accident when the
/// pointer only passed over the field. The date changes only when the user picks it in the calendar or types it.
/// The event is left unhandled, so it still scrolls the dialog or the panel the field is in.
/// </summary>
public class NoWheelCalendarDatePicker : CalendarDatePicker
{
    // The look (the theme and the styles of the app) is that of CalendarDatePicker.
    protected override Type StyleKeyOverride => typeof(CalendarDatePicker);

    // Deliberately does not call the base method: that is the one that changes the date.
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
    }
}
