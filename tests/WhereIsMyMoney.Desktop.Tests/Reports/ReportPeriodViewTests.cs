using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The choice of the period as the user sees it in the header of a report (#86): chips, the range of dates, what is counted.</summary>
public class ReportPeriodViewTests
{
    private sealed record Shown(Control Root, ReportPeriodSelection Selection, FakeReportAgent Agent, ReportViewModelBase Vm)
    {
        public T Find<T>(string name) where T : Control => Root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public bool Visible(string name) =>
            Root.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

        public List<Button> Chips() => Root.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("periodChip")).ToList();

        public Button Chip(string text) => Chips().Single(b => (b.Content as string) == text);

        public string[] SelectedChips() => Chips().Where(b => b.Classes.Contains("selected")).Select(b => (string)b.Content!).ToArray();

        public void Click(Button button)
        {
            Assert.True(button.Command!.CanExecute(button.CommandParameter));
            button.Command.Execute(button.CommandParameter);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static ReportPeriodSelection Selection() =>
        new(new StillClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));

    /// <summary>The choice of the period of a report, as the header of that report shows it: the view speaks to the model of the report.</summary>
    private static Shown Show(ReportPeriodSelection? selection = null)
    {
        selection ??= Selection();
        var agent  = new FakeReportAgent();
        var vm     = new DrainByCategoryViewModel(agent, selection);
        var view   = new ReportPeriodView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new Shown(view, selection, agent, vm);
    }

    private static string Day(int year, int month, int day) =>
        new DateTime(year, month, day).ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    // ── the chips ───────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheChipsAreThePresetsAndTheCustomRange_InThatOrder() => UiTest.Run(() =>
    {
        var s = Show();

        Assert.Equal(["This month", "Last month", "Last 3 months", "This year", "All time", "Custom"],
            s.Chips().Select(b => (string)b.Content!).ToArray());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheChipOfTheCurrentMonthIsTheOneThatIsSelected_ByDefault() => UiTest.Run(() =>
    {
        var s = Show();

        Assert.Equal(["This month"], s.SelectedChips());
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("Last month",    ReportPeriodKind.LastMonth)]
    [InlineData("Last 3 months", ReportPeriodKind.Last3Months)]
    [InlineData("This year",     ReportPeriodKind.ThisYear)]
    [InlineData("All time",      ReportPeriodKind.AllTime)]
    [InlineData("Custom",        ReportPeriodKind.Custom)]
    public Task ChoosingAChip_SelectsItAndOnlyIt(string text, ReportPeriodKind kind) => UiTest.Run(() =>
    {
        var s = Show();

        s.Click(s.Chip(text));

        Assert.Equal(kind, s.Selection.Kind);
        Assert.Equal([text], s.SelectedChips());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheSelectedChipIsTintedWithTheColorOfTheApp_TheOthersAreNot() => UiTest.Run(() =>
    {
        var s = Show();

        var selected = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(s.Chip("This month").Background);
        Assert.Equal(Avalonia.Media.Color.Parse("#247C6AF7"), selected.Color);
        Assert.Equal(Avalonia.Media.Color.Parse("#7C6AF7"), Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(s.Chip("This month").BorderBrush).Color);
        foreach (var chip in s.Chips().Where(c => (string)c.Content! != "This month"))
            Assert.Equal(Avalonia.Media.Colors.Transparent, Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(chip.Background).Color);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheChipThatIsChosenAgainStaysSelected() => UiTest.Run(() =>
    {
        var s = Show();

        s.Click(s.Chip("This month"));

        Assert.Equal(["This month"], s.SelectedChips());
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheChipsFollowTheSelection_WhenItIsChangedElsewhere() => UiTest.Run(() =>
    {
        var s = Show();

        s.Selection.Kind = ReportPeriodKind.ThisYear;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(["This year"], s.SelectedChips());
        return Task.CompletedTask;
    });

    // ── what is counted ─────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheDaysThatAreCounted_AreShown() => UiTest.Run(async () =>
    {
        var s = Show();
        Assert.Equal($"{Day(2026, 12, 1)} – {Day(2026, 12, 31)}", s.Find<TextBlock>("PeriodDescription").Text);

        s.Click(s.Chip("All time"));
        await s.Vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("All time", s.Find<TextBlock>("PeriodDescription").Text);
    });

    [Fact]
    public Task WithoutALimit_TheDaysOfTheFirstAndTheLastTransactionAreShownToo() => UiTest.Run(async () =>
    {
        var s = Show();
        s.Agent.Days = new DaySpan(new DateOnly(2015, 1, 25), new DateOnly(2029, 12, 31));

        s.Click(s.Chip("All time"));
        await s.Vm.ReloadTask;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal($"All time ({Day(2015, 1, 25)} – {Day(2029, 12, 31)})", s.Find<TextBlock>("PeriodDescription").Text);
    });

    // ── the custom range ────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheRangeOfDatesIsThereOnlyForTheCustomChip() => UiTest.Run(() =>
    {
        var s = Show();
        Assert.False(s.Visible("RangeFromPicker"));
        Assert.False(s.Visible("RangeToPicker"));

        s.Click(s.Chip("Custom"));

        Assert.True(s.Visible("RangeFromPicker"));
        Assert.True(s.Visible("RangeToPicker"));

        s.Click(s.Chip("This year"));

        Assert.False(s.Visible("RangeFromPicker"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheDatesThatAreChosen_AreTheRangeOfTheSelection() => UiTest.Run(() =>
    {
        var s = Show();
        s.Click(s.Chip("Custom"));

        s.Find<NoWheelCalendarDatePicker>("RangeFromPicker").SelectedDate = new DateTime(2026, 3, 5);
        s.Find<NoWheelCalendarDatePicker>("RangeToPicker").SelectedDate   = new DateTime(2026, 4, 6);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new DateTime(2026, 3, 5), s.Selection.From);
        Assert.Equal(new DateTime(2026, 4, 6), s.Selection.To);
        Assert.Equal(ReportPeriod.Custom(new DateOnly(2026, 3, 5), new DateOnly(2026, 4, 6)), s.Selection.Period);
        Assert.Equal($"{Day(2026, 3, 5)} – {Day(2026, 4, 6)}", s.Find<TextBlock>("PeriodDescription").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheDatesOfTheSelection_AreInThePickers() => UiTest.Run(() =>
    {
        var selection = Selection();
        selection.From = new DateTime(2026, 3, 5);
        selection.To   = new DateTime(2026, 4, 6);
        var s = Show(selection);
        s.Click(s.Chip("Custom"));

        Assert.Equal(new DateTime(2026, 3, 5), s.Find<NoWheelCalendarDatePicker>("RangeFromPicker").SelectedDate);
        Assert.Equal(new DateTime(2026, 4, 6), s.Find<NoWheelCalendarDatePicker>("RangeToPicker").SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AClearedDateIsNoLimit() => UiTest.Run(() =>
    {
        var s = Show();
        s.Click(s.Chip("Custom"));
        s.Find<NoWheelCalendarDatePicker>("RangeFromPicker").SelectedDate = new DateTime(2026, 3, 5);
        Dispatcher.UIThread.RunJobs();

        s.Find<NoWheelCalendarDatePicker>("RangeFromPicker").SelectedDate = null;
        Dispatcher.UIThread.RunJobs();

        Assert.Null(s.Selection.From);
        Assert.Equal("All time", s.Find<TextBlock>("PeriodDescription").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ARangeThatStartsAfterItEnds_IsReportedInRed_AndTheCountedDaysStay() => UiTest.Run(() =>
    {
        var s = Show();
        s.Click(s.Chip("Custom"));
        s.Find<NoWheelCalendarDatePicker>("RangeFromPicker").SelectedDate = new DateTime(2026, 3, 5);
        s.Find<NoWheelCalendarDatePicker>("RangeToPicker").SelectedDate   = new DateTime(2026, 4, 6);
        Dispatcher.UIThread.RunJobs();
        Assert.False(s.Visible("PeriodError"));

        s.Find<NoWheelCalendarDatePicker>("RangeFromPicker").SelectedDate = new DateTime(2026, 5, 1);
        Dispatcher.UIThread.RunJobs();

        Assert.True(s.Visible("PeriodError"));
        Assert.Equal("The start date is after the end date.", s.Find<TextBlock>("PeriodError").Text);
        Assert.Equal($"{Day(2026, 3, 5)} – {Day(2026, 4, 6)}", s.Find<TextBlock>("PeriodDescription").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheErrorGoesAway_WhenTheRangeIsMended() => UiTest.Run(() =>
    {
        var s = Show();
        s.Click(s.Chip("Custom"));
        s.Find<NoWheelCalendarDatePicker>("RangeFromPicker").SelectedDate = new DateTime(2026, 5, 1);
        s.Find<NoWheelCalendarDatePicker>("RangeToPicker").SelectedDate   = new DateTime(2026, 4, 6);
        Dispatcher.UIThread.RunJobs();
        Assert.True(s.Visible("PeriodError"));

        s.Find<NoWheelCalendarDatePicker>("RangeToPicker").SelectedDate = new DateTime(2026, 6, 1);
        Dispatcher.UIThread.RunJobs();

        Assert.False(s.Visible("PeriodError"));
        return Task.CompletedTask;
    });
}
