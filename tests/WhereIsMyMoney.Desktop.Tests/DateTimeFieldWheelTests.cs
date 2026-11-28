using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The mouse wheel (or two fingers on a touchpad) over the date field never changes the date (#44), and the event stays
/// unhandled, so that it still scrolls whatever is around the field.
/// </summary>
public class DateTimeFieldWheelTests
{
    private static readonly DateTime Date = new(2026, 11, 20);

    private static (DateTimeField Field, Window Window) Show()
    {
        var field = new DateTimeField { SelectedDate = Date, Hour = 10, Minute = 30 };
        var window = new Window { Content = field, Width = 500, Height = 600 };   // tall enough for the calendar that opens below the field
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (field, window);
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static CalendarDatePicker PickerOf(Control field) => Find<CalendarDatePicker>(field, "DatePicker");

    private static Point CenterOf(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    /// <summary>Turns the wheel with the pointer over the middle of a control, as the user does.</summary>
    private static void Wheel(Window window, Control over, double deltaY, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var point = CenterOf(over, window);
        window.MouseMove(point);
        window.MouseWheel(point, new Vector(0, deltaY), modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Counts the wheel events that reach the window, that is the ones nobody has handled on the way up.</summary>
    private static Func<int> CountUnhandledWheels(Window window)
    {
        var count = 0;
        window.AddHandler(InputElement.PointerWheelChangedEvent, (_, _) => count++, RoutingStrategies.Bubble);
        return () => count;
    }

    // ── The date field alone ────────────────────────────────────────────────────

    [Theory]
    [InlineData(1.0, false, RawInputModifiers.None)]
    [InlineData(-1.0, false, RawInputModifiers.None)]
    [InlineData(1.0, true, RawInputModifiers.None)]
    [InlineData(-1.0, true, RawInputModifiers.None)]
    [InlineData(-1.0, false, RawInputModifiers.Control)]
    [InlineData(1.0, true, RawInputModifiers.Shift)]
    public Task TheWheelOverTheDate_NeverChangesIt(double deltaY, bool focused, RawInputModifiers modifiers) => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var picker = PickerOf(field);
        if (focused)
        {
            Find<TextBox>(picker, "PART_TextBox").Focus();
            Dispatcher.UIThread.RunJobs();
        }

        for (var i = 0; i < 5; i++)
            Wheel(window, picker, deltaY, modifiers);

        Assert.Equal(Date, picker.SelectedDate);
        Assert.Equal(Date, field.SelectedDate);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    public Task TheWheelOverTheDate_IsNotHandled_SoItScrollsWhatIsAround(double deltaY) => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var unhandled = CountUnhandledWheels(window);

        Wheel(window, PickerOf(field), deltaY);

        Assert.Equal(1, unhandled());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheWheelOverTheTimeBoxes_StillReachesTheWindow_AndLeavesTheDateAlone() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var unhandled = CountUnhandledWheels(window);

        Wheel(window, Find<NumericUpDown>(field, "HourBox"), 1);

        Assert.Equal(1, unhandled());
        Assert.Equal(Date, field.SelectedDate);
        Assert.Equal(10, field.Hour);
        return Task.CompletedTask;
    });

    // ── The field keeps its look and the ways to change the date on purpose ─────

    [Fact]
    public Task TheDateField_KeepsItsTemplate_AndShowsTheDate() => UiTest.Run(() =>
    {
        var (field, _) = Show();

        // a control that does not get the style of CalendarDatePicker has no template, and so no text box and no calendar
        Assert.Equal("20.11.2026", Find<TextBox>(PickerOf(field), "PART_TextBox").Text);
        Assert.NotNull(Find<Popup>(PickerOf(field), "PART_Popup"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TypingADate_StillChangesIt() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = Find<TextBox>(PickerOf(field), "PART_TextBox");
        box.Focus();
        Dispatcher.UIThread.RunJobs();

        box.Text = "24.12.2026";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new DateTime(2026, 12, 24), field.SelectedDate);
        return Task.CompletedTask;
    });

    private static Calendar OpenCalendar(CalendarDatePicker picker)
    {
        picker.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        return (Calendar)Find<Popup>(picker, "PART_Popup").Child!;
    }

    [Fact]
    public Task ClickingADayInTheCalendar_StillChangesTheDate() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var calendar = OpenCalendar(PickerOf(field));

        var day = calendar.GetVisualDescendants().OfType<CalendarDayButton>()
            .First(b => b.IsEffectivelyVisible && (b.DataContext as DateTime?) == new DateTime(2026, 11, 25));
        var point = CenterOf(day, window);
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new DateTime(2026, 11, 25), field.SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheWheelInsideTheOpenCalendar_StillChangesTheMonth_NotTheDate() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var picker = PickerOf(field);
        var calendar = OpenCalendar(picker);
        var shown = calendar.DisplayDate;

        Wheel(window, calendar, -1);

        Assert.NotEqual(shown, calendar.DisplayDate);
        Assert.Equal(Date, picker.SelectedDate);
        Assert.Equal(Date, field.SelectedDate);
        return Task.CompletedTask;
    });

    // ── The places where the field is used ──────────────────────────────────────

    [Fact]
    public Task InTheTransactionDialog_TheWheelOverTheDate_DoesNotChangeIt_AndScrollsTheDialog() => UiTest.Run(async () =>
    {
        var eur = new Currency { Code = "EUR", Name = "Euro" };
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([eur]),
            new FakeCategoryAgent([]), counterpartyAgent: new FakeCounterpartyAgent([]), tagAgent: new FakeTagAgent([]));
        await vm.LoadAsync();
        vm.SelectedDate = Date;
        vm.IsDetailsExpanded = true;   // the details make the dialog taller than its frame, so that it scrolls
        var view = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().First();
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, "the dialog has to be scrollable for this test");
        var picker = PickerOf(view.GetVisualDescendants().OfType<DateTimeField>().Single());
        scroll.Offset = new Vector(0, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.True(picker.IsEffectivelyVisible && picker.TranslatePoint(new Point(1, 1), window) is { Y: > 0 } and { Y: < 600 },
            "the date field has to be in view for this test");

        Wheel(window, picker, -1);

        Assert.Equal(Date, vm.SelectedDate);
        Assert.True(scroll.Offset.Y > 0, $"the dialog did not scroll (offset {scroll.Offset})");
    });

    [Fact]
    public Task InTheFilters_TheWheelOverFromAndTo_DoesNotChangeThem() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var eur = new Currency { Code = "EUR", Name = "Euro" };
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([eur]),
            showOverlay: _ => { }, categoryAgent: db.Categories, counterpartyAgent: db.Counterparties, tagAgent: db.Tags);
        await vm.LoadAsync();
        var view = new TransactionListView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        vm.IsFilterPanelOpen = true;
        vm.FromDate = new DateTime(2026, 11, 10);
        vm.ToDate = new DateTime(2026, 11, 20);
        Dispatcher.UIThread.RunJobs();
        var unhandled = CountUnhandledWheels(window);

        Wheel(window, PickerOf(Find<DateTimeField>(view, "FromField")), 1);
        Wheel(window, PickerOf(Find<DateTimeField>(view, "ToField")), -1);

        Assert.Equal(new DateTime(2026, 11, 10), vm.FromDate);
        Assert.Equal(new DateTime(2026, 11, 20), vm.ToDate);
        Assert.Equal(2, unhandled());
    });
}
