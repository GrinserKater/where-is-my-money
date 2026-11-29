using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The date + 24h time field shared by the Add/Edit transaction dialog and the list filter.</summary>
public class DateTimeFieldTests
{
    private static DateTimeField Show(Action<DateTimeField>? configure = null)
    {
        var field = new DateTimeField { SelectedDate = new DateTime(2026, 11, 20), Hour = 10, Minute = 30 };
        configure?.Invoke(field);
        var window = new Window { Content = field, Width = 500, Height = 200 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return field;
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(DateTimeField field, string buttonName)
    {
        Find<Button>(field, buttonName).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    // ── Display ─────────────────────────────────────────────────────────────────

    [Fact]
    public Task ShowsTheDateAndTheTime() => UiTest.Run(() =>
    {
        var field = Show();

        Assert.Equal(new DateTime(2026, 11, 20), Find<CalendarDatePicker>(field, "DatePicker").SelectedDate);
        Assert.Equal(10, Find<NumericUpDown>(field, "HourBox").Value);
        Assert.Equal(30, Find<NumericUpDown>(field, "MinuteBox").Value);
        return Task.CompletedTask;
    });

    [Fact]
    public Task FollowsTheProperties_WhenTheyChange() => UiTest.Run(() =>
    {
        var field = Show();

        field.SelectedDate = new DateTime(2025, 1, 2);
        field.Hour = 7;
        field.Minute = 5;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new DateTime(2025, 1, 2), Find<CalendarDatePicker>(field, "DatePicker").SelectedDate);
        Assert.Equal(7, Find<NumericUpDown>(field, "HourBox").Value);
        Assert.Equal(5, Find<NumericUpDown>(field, "MinuteBox").Value);
        return Task.CompletedTask;
    });

    [Fact]
    public Task PickingADate_UpdatesSelectedDate() => UiTest.Run(() =>
    {
        var field = Show();

        Find<CalendarDatePicker>(field, "DatePicker").SelectedDate = new DateTime(2026, 12, 24);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new DateTime(2026, 12, 24), field.SelectedDate);
        return Task.CompletedTask;
    });

    // ── Arrows ──────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("HourUpButton", 23, 0)]
    [InlineData("HourUpButton", 9, 10)]
    [InlineData("HourDownButton", 0, 23)]
    [InlineData("HourDownButton", 10, 9)]
    public Task HourArrows_StepAndWrapAround(string button, int from, int expected) => UiTest.Run(() =>
    {
        var field = Show(f => f.Hour = from);

        Click(field, button);

        Assert.Equal(expected, field.Hour);
        Assert.Equal(30, field.Minute);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("MinuteUpButton", 59, 0)]
    [InlineData("MinuteUpButton", 30, 31)]
    [InlineData("MinuteDownButton", 0, 59)]
    [InlineData("MinuteDownButton", 30, 29)]
    public Task MinuteArrows_StepAndWrapAround(string button, int from, int expected) => UiTest.Run(() =>
    {
        var field = Show(f => f.Minute = from);

        Click(field, button);

        Assert.Equal(expected, field.Minute);
        Assert.Equal(10, field.Hour);
        return Task.CompletedTask;
    });

    // ── Typing a number ─────────────────────────────────────────────────────────

    [Fact]
    public Task TypingTheHour_UpdatesTheHour() => UiTest.Run(() =>
    {
        var field = Show();

        Find<NumericUpDown>(field, "HourBox").Value = 18;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(18, field.Hour);
        Assert.Equal(30, field.Minute);
        return Task.CompletedTask;
    });

    // ── Empty time ("--:--") ────────────────────────────────────────────────────

    [Fact]
    public Task WithoutATime_BothBoxesAreEmpty() => UiTest.Run(() =>
    {
        var field = Show(f => { f.AllowEmptyTime = true; f.HasTime = false; });

        Assert.Null(Find<NumericUpDown>(field, "HourBox").Value);
        Assert.Null(Find<NumericUpDown>(field, "MinuteBox").Value);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnArrowOnAnEmptyTime_SetsMidnight() => UiTest.Run(() =>
    {
        var field = Show(f => { f.AllowEmptyTime = true; f.HasTime = false; f.Hour = 15; f.Minute = 45; });

        Click(field, "HourUpButton");

        Assert.True(field.HasTime);
        Assert.Equal(0, field.Hour);
        Assert.Equal(0, field.Minute);
        Assert.Equal(0, Find<NumericUpDown>(field, "HourBox").Value);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TypingTheHourOnAnEmptyTime_SetsTheTime_WithMinutesAtZero() => UiTest.Run(() =>
    {
        var field = Show(f => { f.AllowEmptyTime = true; f.HasTime = false; f.Minute = 45; });

        Find<NumericUpDown>(field, "HourBox").Value = 9;
        Dispatcher.UIThread.RunJobs();

        Assert.True(field.HasTime);
        Assert.Equal(9, field.Hour);
        Assert.Equal(0, field.Minute);
        return Task.CompletedTask;
    });

    [Fact]
    public Task EmptyingABox_ClearsTheTime_WhenItMayBeEmpty() => UiTest.Run(() =>
    {
        var field = Show(f => f.AllowEmptyTime = true);

        Find<NumericUpDown>(field, "HourBox").Value = null;
        Dispatcher.UIThread.RunJobs();

        Assert.False(field.HasTime);
        return Task.CompletedTask;
    });

    [Fact]
    public Task EmptyingABox_BringsTheTimeBack_WhenItMustHaveOne() => UiTest.Run(() =>
    {
        var field = Show();

        Find<NumericUpDown>(field, "HourBox").Value = null;
        Dispatcher.UIThread.RunJobs();

        Assert.True(field.HasTime);
        Assert.Equal(10, field.Hour);
        Assert.Equal(10, Find<NumericUpDown>(field, "HourBox").Value);
        return Task.CompletedTask;
    });

    // ── The clear button ────────────────────────────────────────────────────────

    private static bool CanClick(DateTimeField field)
    {
        var button = Find<Button>(field, "ClearButton");
        return button.Opacity > 0 && button.IsHitTestVisible && button.Focusable;
    }

    [Fact]
    public Task WithNothingToClear_TheButtonIsThereButInvisibleAndInert() => UiTest.Run(() =>
    {
        // a field that starts empty (a date set and cleared again at once would leave its text in the box, and that is something to clear)
        var field = new DateTimeField { CanClearDate = true, AllowEmptyTime = true, HasTime = false };
        new Window { Content = field, Width = 500, Height = 200 }.Show();
        Dispatcher.UIThread.RunJobs();

        var button = Find<Button>(field, "ClearButton");
        Assert.True(button.IsVisible);
        Assert.Equal(0, button.Opacity);
        Assert.False(button.IsHitTestVisible);
        Assert.False(button.Focusable);

        // ...but it already has its room, so it does not push anything when it appears
        Assert.Equal(26, button.Bounds.Width);
        Assert.True(button.Bounds.Right <= field.Bounds.Width, $"button {button.Bounds} / field {field.Bounds}");
        Assert.Equal(32, Find<Grid>(field, "LayoutGrid").ColumnDefinitions[5].Width.Value);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButton_AppearsWhenTheDateOrTheTimeIsSet() => UiTest.Run(() =>
    {
        var field = Show(f => { f.CanClearDate = true; f.AllowEmptyTime = true; f.SelectedDate = null; f.HasTime = false; });

        field.SelectedDate = new DateTime(2026, 11, 20);
        Dispatcher.UIThread.RunJobs();
        Assert.True(CanClick(field));
        var shown = Find<Button>(field, "ClearButton");
        Assert.Equal(1, shown.Opacity);
        Assert.True(shown.IsHitTestVisible);
        Assert.True(shown.Focusable);

        field.SelectedDate = null;
        field.HasTime = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(CanClick(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheButton_ClearsTheDateAndTheTime_WhenBothMayBeEmpty() => UiTest.Run(() =>
    {
        var field = Show(f => { f.CanClearDate = true; f.AllowEmptyTime = true; });

        Click(field, "ClearButton");

        Assert.Null(field.SelectedDate);
        Assert.False(field.HasTime);
        Assert.Null(Find<CalendarDatePicker>(field, "DatePicker").SelectedDate);
        Assert.Null(Find<NumericUpDown>(field, "HourBox").Value);
        Assert.False(CanClick(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenOnlyTheTimeMayBeEmpty_TheButtonClearsJustTheTime() => UiTest.Run(() =>
    {
        var field = Show(f => f.AllowEmptyTime = true);

        Click(field, "ClearButton");

        Assert.False(field.HasTime);
        Assert.Equal(new DateTime(2026, 11, 20), field.SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenOnlyTheDateMayBeCleared_TheButtonClearsJustTheDate() => UiTest.Run(() =>
    {
        var field = Show(f => f.CanClearDate = true);

        Click(field, "ClearButton");

        Assert.Null(field.SelectedDate);
        Assert.True(field.HasTime);
        Assert.Equal(10, field.Hour);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhenNothingMayBeCleared_TheButtonNeverAppears_AndTakesNoRoom() => UiTest.Run(() =>
    {
        var field = Show();

        Assert.False(CanClick(field));
        Assert.Equal(0, Find<Grid>(field, "LayoutGrid").ColumnDefinitions[5].Width.Value);
        return Task.CompletedTask;
    });

    // ── Layout ──────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheTimeBoxes_HaveTheirOwnWidth_AndDoNotOverlapAnything() => UiTest.Run(() =>
    {
        var field = Show(f => { f.CanClearDate = true; f.AllowEmptyTime = true; });
        var date   = Find<CalendarDatePicker>(field, "DatePicker");
        var hour   = Find<NumericUpDown>(field, "HourBox");
        var minute = Find<NumericUpDown>(field, "MinuteBox");

        Assert.Equal(52, hour.Bounds.Width);
        Assert.Equal(52, minute.Bounds.Width);
        Assert.True(date.Bounds.Right <= hour.Bounds.X, $"date {date.Bounds} / hour {hour.Bounds}");
        Assert.True(hour.Bounds.Right <= minute.Bounds.X, $"hour {hour.Bounds} / minute {minute.Bounds}");
        return Task.CompletedTask;
    });

    [Fact]
    public Task SettingTheDateAndTheTime_MovesNothing() => UiTest.Run(() =>
    {
        var field = Show(f => { f.CanClearDate = true; f.AllowEmptyTime = true; f.SelectedDate = null; f.HasTime = false; });
        string Layout() => string.Join(" | ", new[] { "DatePicker", "HourBox", "MinuteBox", "ClearButton" }
            .Select(n => Find<Control>(field, n).Bounds.ToString()));
        var before = Layout();

        field.SelectedDate = new DateTime(2026, 11, 20);
        field.Hour = 7; field.Minute = 5; field.HasTime = true;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before, Layout());
        return Task.CompletedTask;
    });

    // ── In the Add/Edit transaction dialog ──────────────────────────────────────

    [Fact]
    public Task TheDialog_UsesTheField_BoundBothWays() => UiTest.Run(async () =>
    {
        var eur = new Currency { Code = "EUR", Name = "Euro" };
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([eur]),
            new FakeCategoryAgent([]), counterpartyAgent: new FakeCounterpartyAgent([]), tagAgent: new FakeTagAgent([]));
        await vm.LoadAsync();
        var view = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 1100 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var field = view.GetVisualDescendants().OfType<DateTimeField>().Single();
        Assert.False(field.AllowEmptyTime);
        Assert.False(field.CanClearDate);

        // view model → field
        vm.SelectedDate = new DateTime(2026, 3, 4);
        vm.TimeHour = 21;
        vm.TimeMinute = 8;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new DateTime(2026, 3, 4), field.SelectedDate);
        Assert.Equal(21, field.Hour);
        Assert.Equal(8, field.Minute);

        // field → view model
        Click(field, "HourUpButton");
        Click(field, "MinuteDownButton");
        Find<CalendarDatePicker>(field, "DatePicker").SelectedDate = new DateTime(2026, 5, 6);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(22, vm.TimeHour);
        Assert.Equal(7, vm.TimeMinute);
        Assert.Equal(new DateTime(2026, 5, 6), vm.SelectedDate);
    });
}
