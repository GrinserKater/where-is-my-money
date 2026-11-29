using Avalonia.Controls;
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
/// A date typed into the date field is taken over as soon as it is a complete valid date (#49), not only when the field
/// loses the focus or on Enter. Until then the "Save" button of the dialog and the filters did not react.
/// </summary>
public class DateTimeFieldTypingTests
{
    private static readonly DateTime Date = new(2026, 11, 20);

    private static (DateTimeField Field, Window Window) Show(Action<DateTimeField>? configure = null)
    {
        var field = new DateTimeField { SelectedDate = Date, Hour = 10, Minute = 30 };
        configure?.Invoke(field);
        var window = new Window { Content = field, Width = 500, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (field, window);
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static TextBox BoxOf(Control field) => Find<TextBox>(Find<CalendarDatePicker>(field, "DatePicker"), "PART_TextBox");

    /// <summary>What the user does: puts the cursor in the box and the text there (the box keeps the focus).</summary>
    private static TextBox Type(Control field, string text)
    {
        var box = BoxOf(field);
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        box.Text = text;
        Dispatcher.UIThread.RunJobs();
        return box;
    }

    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        window.KeyRelease(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    // ── The field alone ──────────────────────────────────────────────────────────────────

    [Fact]
    public Task ACompleteDate_IsTakenOverAtOnce_WithoutEnterAndWithoutLeavingTheField() => UiTest.Run(() =>
    {
        var (field, _) = Show();

        var box = Type(field, "24.12.2026");

        Assert.Equal(new DateTime(2026, 12, 24), field.SelectedDate);
        Assert.Equal(new DateTime(2026, 12, 24), Find<CalendarDatePicker>(field, "DatePicker").SelectedDate);
        Assert.True(box.IsFocused);
        Assert.Equal("24.12.2026", box.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TypingCharacterByCharacter_ChangesTheDateOnlyWhenItIsComplete_AndNeverRewritesTheText() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = BoxOf(field);
        box.Focus();
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();

        const string typed = "24.12.2026";
        for (var i = 0; i < typed.Length; i++)
        {
            window.KeyTextInput(typed[i].ToString());
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(typed[..(i + 1)], box.Text);
            Assert.Equal(i + 1, box.CaretIndex);   // the cursor stays where the user is typing
            Assert.Equal(i + 1 < typed.Length ? Date : new DateTime(2026, 12, 24), field.SelectedDate);
        }
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("20.11.202")]
    [InlineData("20.11.26")]
    [InlineData("2.1.2026")]
    [InlineData("31.02.2026")]
    [InlineData("32.01.2026")]
    [InlineData("20.13.2026")]
    [InlineData("abc")]
    [InlineData("20/11/2026")]
    public Task AnIncompleteOrInvalidText_ChangesNothing_AndIsNotRewritten(string text) => UiTest.Run(() =>
    {
        var (field, _) = Show();

        var box = Type(field, text);

        Assert.Equal(Date, field.SelectedDate);
        Assert.Equal(text, box.Text);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("01.01.0001", 1, 1, 1)]
    [InlineData("20.11.1899", 1899, 11, 20)]
    [InlineData("20.11.2101", 2101, 11, 20)]
    [InlineData("24.12.9990", 9990, 12, 24)]
    [InlineData("31.12.9999", 9999, 12, 31)]
    public Task AnyYear_IsTakenOverAtOnce_AsTheCalendarAllowsIt(string text, int year, int month, int day) => UiTest.Run(() =>
    {
        var (field, _) = Show();

        Type(field, text);

        Assert.Equal(new DateTime(year, month, day), field.SelectedDate);
        return Task.CompletedTask;
    });

    // ── An empty text ────────────────────────────────────────────────────────────────────

    [Fact]
    public Task AnEmptyText_ClearsTheDate_WhereItMayBeCleared() => UiTest.Run(() =>
    {
        var (field, _) = Show(f => f.CanClearDate = true);

        Type(field, "");

        Assert.Null(field.SelectedDate);
        Assert.Null(Find<CalendarDatePicker>(field, "DatePicker").SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AnEmptyText_ChangesNothing_WhereTheDateIsRequired() => UiTest.Run(() =>
    {
        var (field, _) = Show();

        var box = Type(field, "");

        Assert.Equal(Date, field.SelectedDate);
        Assert.Equal("", box.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TypingADateAgain_AfterTheDateWasCleared_Works() => UiTest.Run(() =>
    {
        var (field, _) = Show(f => f.CanClearDate = true);
        Type(field, "");

        Type(field, "05.06.2027");

        Assert.Equal(new DateTime(2027, 6, 5), field.SelectedDate);
        return Task.CompletedTask;
    });

    // ── The clear button ─────────────────────────────────────────────────────────────────

    /// <summary>A date field of the filters: the date and the time may be cleared, and it starts empty.</summary>
    private static (DateTimeField Field, Window Window) ShowFilterField()
    {
        var field = new DateTimeField { CanClearDate = true, AllowEmptyTime = true, HasTime = false };
        var window = new Window { Content = field, Width = 500, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (field, window);
    }

    private static bool CanClick(Control field)
    {
        var button = Find<Button>(field, "ClearButton");
        return button.Opacity > 0 && button.IsHitTestVisible && button.Focusable;
    }

    private static void ClickClear(Control field)
    {
        Find<Button>(field, "ClearButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData("1")]
    [InlineData("10.11.20")]
    [InlineData("31.02.2026")]
    [InlineData("abc")]
    public Task AnyText_ShowsTheClearButton_WhereTheDateMayBeCleared(string text) => UiTest.Run(() =>
    {
        var (field, _) = ShowFilterField();
        Assert.False(CanClick(field));

        Type(field, text);

        Assert.Null(field.SelectedDate);
        Assert.True(CanClick(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheClearButton_ClearsAnIncompleteText() => UiTest.Run(() =>
    {
        var (field, _) = ShowFilterField();
        var box = Type(field, "10.11.20");

        ClickClear(field);

        Assert.Equal("", box.Text);
        Assert.Null(field.SelectedDate);
        Assert.False(CanClick(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheClearButton_ClearsADateThatWasTyped_AndTheTime() => UiTest.Run(() =>
    {
        var (field, _) = ShowFilterField();
        var box = Type(field, "10.11.2026");
        field.Hour = 7; field.Minute = 5; field.HasTime = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(CanClick(field));

        ClickClear(field);

        Assert.Equal("", box.Text);
        Assert.Null(field.SelectedDate);
        Assert.False(field.HasTime);
        Assert.False(CanClick(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheClearButton_GoesAwayWhenTheTextIsEmptied() => UiTest.Run(() =>
    {
        var (field, _) = ShowFilterField();
        Type(field, "10.11.20");
        Assert.True(CanClick(field));

        Type(field, "");

        Assert.False(CanClick(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhereTheDateIsRequired_AnIncompleteText_ShowsNoClearButton() => UiTest.Run(() =>
    {
        var (field, _) = Show();

        Type(field, "10.11.20");

        Assert.False(CanClick(field));
        return Task.CompletedTask;
    });

    [Fact]
    public Task InTheFilters_AnIncompleteText_ShowsTheClearButtonOfTheField_ButNotClearFilters() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm) = await ShowFiltersAsync(db);
        var from = Find<DateTimeField>(view, "FromField");

        Type(from, "10.11.20");

        Assert.True(CanClick(from));
        Assert.False(vm.IsFiltering);
        Assert.False(Find<Button>(view, "ClearFiltersButton").IsEffectivelyVisible);
    });

    // ── What stays as it was ─────────────────────────────────────────────────────────────

    [Fact]
    public Task Enter_CorrectsAnInvalidText_ToTheLastValidDate() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = Type(field, "abc");

        Press(window, Key.Enter, PhysicalKey.Enter);

        Assert.Equal("20.11.2026", box.Text);
        Assert.Equal(Date, field.SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task LeavingTheField_CorrectsAnInvalidText_ToTheLastValidDate() => UiTest.Run(() =>
    {
        var (field, _) = Show();
        var box = Type(field, "31.02.2026");

        Find<NumericUpDown>(field, "HourBox").Focus();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("20.11.2026", box.Text);
        Assert.Equal(Date, field.SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ADateSetFromCode_ShowsInTheBox_AndDoesNotComeBackAsATypedDate() => UiTest.Run(() =>
    {
        var (field, _) = Show();

        field.SelectedDate = new DateTime(2025, 1, 2);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("02.01.2025", BoxOf(field).Text);
        Assert.Equal(new DateTime(2025, 1, 2), field.SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TypingTheDateThatIsAlreadySet_LeavesTheValueAsItWas() => UiTest.Run(() =>
    {
        // the date may come with a time of the day from the model; typing the same day again must not cut it off
        var (field, _) = Show(f => f.SelectedDate = Date.AddHours(5));
        Type(field, "");

        Type(field, "20.11.2026");

        Assert.Equal(Date.AddHours(5), field.SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTime_IsKeptWhenADateIsTyped() => UiTest.Run(() =>
    {
        var (field, _) = Show();

        Type(field, "24.12.2026");

        Assert.Equal(10, field.Hour);
        Assert.Equal(30, field.Minute);
        return Task.CompletedTask;
    });

    // ── In the transaction dialog ────────────────────────────────────────────────────────

    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static AddEditTransactionViewModel DialogVm(FakeTransactionAgent agent, Transaction? edit = null) => new(
        Guid.NewGuid(), "EUR", () => { }, agent, new FakeCurrencyAgent([Eur]), new FakeCategoryAgent([]),
        editTransaction: edit, counterpartyAgent: new FakeCounterpartyAgent([]), tagAgent: new FakeTagAgent([]));

    private static (AddEditTransactionView View, Window Window) ShowDialog(AddEditTransactionViewModel vm)
    {
        var view = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, window);
    }

    [Fact]
    public Task InTheDialog_WhenEditing_ATypedDate_EnablesSaveAtOnce() => UiTest.Run(async () =>
    {
        var when = new DateTimeOffset(2026, 3, 14, 9, 30, 0, TimeSpan.Zero);
        var tx = new Transaction
        {
            Id = Guid.CreateVersion7(), AccountId = Guid.NewGuid(), Type = TransactionType.Expense,
            Amount = 40m, ConvertedAmount = 40m, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m,
            IsDebit = true, Description = "dinner", TransactionDate = when, CreatedAt = when, UpdatedAt = when,
        };
        var vm = DialogVm(new FakeTransactionAgent(), tx);
        await vm.LoadAsync();
        var (view, _) = ShowDialog(vm);
        Assert.False(vm.SaveCommand.CanExecute(null));

        var box = Type(view.GetVisualDescendants().OfType<DateTimeField>().Single(), "24.12.2026");

        Assert.Equal(new DateTime(2026, 12, 24), vm.SelectedDate);
        Assert.True(vm.SaveCommand.CanExecute(null));
        Assert.True(box.IsFocused);
    });

    [Fact]
    public Task InTheDialog_ADateFarInTheFuture_CanBeEditedByTyping_AndEnablesSaveAtOnce() => UiTest.Run(async () =>
    {
        var when = new DateTimeOffset(9999, 12, 24, 12, 0, 0, TimeSpan.Zero);
        var tx = new Transaction
        {
            Id = Guid.CreateVersion7(), AccountId = Guid.NewGuid(), Type = TransactionType.Expense,
            Amount = 10m, ConvertedAmount = 10m, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m,
            IsDebit = true, TransactionDate = when, CreatedAt = when, UpdatedAt = when,
        };
        var vm = DialogVm(new FakeTransactionAgent(), tx);
        await vm.LoadAsync();
        var (view, _) = ShowDialog(vm);
        Assert.False(vm.SaveCommand.CanExecute(null));

        Type(view.GetVisualDescendants().OfType<DateTimeField>().Single(), "24.12.9990");

        Assert.Equal(new DateTime(9990, 12, 24), vm.SelectedDate);
        Assert.True(vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task InTheDialog_WhenAdding_ATypedDate_IsTheOneThatIsSaved() => UiTest.Run(async () =>
    {
        var agent = new FakeTransactionAgent();
        var vm = DialogVm(agent);
        await vm.LoadAsync();
        vm.AmountText = "10";
        var (view, _) = ShowDialog(vm);

        Type(view.GetVisualDescendants().OfType<DateTimeField>().Single(), "24.12.2026");
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(new DateTime(2026, 12, 24), Assert.Single(agent.Added).TransactionDate.ToLocalTime().Date);
    });

    [Fact]
    public Task InTheDialog_AnEmptyText_DoesNotClearTheRequiredDate() => UiTest.Run(async () =>
    {
        var vm = DialogVm(new FakeTransactionAgent());
        await vm.LoadAsync();
        vm.SelectedDate = Date;
        var (view, _) = ShowDialog(vm);

        Type(view.GetVisualDescendants().OfType<DateTimeField>().Single(), "");

        Assert.Equal(Date, vm.SelectedDate);
    });

    // ── In the filters ───────────────────────────────────────────────────────────────────

    private static async Task<(TransactionListView View, TransactionListViewModel Vm)> ShowFiltersAsync(TestDatabase db)
    {
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]),
            showOverlay: _ => { }, categoryAgent: db.Categories, counterpartyAgent: db.Counterparties, tagAgent: db.Tags);
        await vm.LoadAsync();
        var view = new TransactionListView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        vm.IsFilterPanelOpen = true;
        Dispatcher.UIThread.RunJobs();
        return (view, vm);
    }

    [Fact]
    public Task InTheFilters_ATypedDate_FiltersAtOnce_InFromAndTo() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm) = await ShowFiltersAsync(db);

        Type(Find<DateTimeField>(view, "FromField"), "10.11.2026");
        Type(Find<DateTimeField>(view, "ToField"), "20.11.2026");

        Assert.Equal(new DateTime(2026, 11, 10), vm.FromDate);
        Assert.Equal(new DateTime(2026, 11, 20), vm.ToDate);
    });

    [Fact]
    public Task InTheFilters_AnEmptyText_ClearsTheDateAtOnce() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm) = await ShowFiltersAsync(db);
        vm.FromDate = new DateTime(2026, 11, 10);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new DateTime(2026, 11, 10), vm.FromDate);

        Type(Find<DateTimeField>(view, "FromField"), "");

        Assert.Null(vm.FromDate);
    });

    [Fact]
    public Task InTheFilters_AnIncompleteText_ChangesNothing() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm) = await ShowFiltersAsync(db);
        vm.FromDate = new DateTime(2026, 11, 10);
        Dispatcher.UIThread.RunJobs();

        Type(Find<DateTimeField>(view, "FromField"), "10.11.20");

        Assert.Equal(new DateTime(2026, 11, 10), vm.FromDate);
    });
}
