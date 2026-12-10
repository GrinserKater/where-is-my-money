using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The date field and the Tab character (#75). On macOS the Tab key that moves the focus into the date field is followed by a text
/// input event with the Tab character, which reaches the date box that has just got the focus. It replaced the selected date (the
/// box looked empty) and joined the date that was typed afterwards, so that text was no date and the old date came back when the field
/// lost the focus. The date box ignores control characters.
/// </summary>
public class DateTimeFieldStrayCharacterTests
{
    private static readonly DateTime Date = new(2026, 11, 20);
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static CalendarDatePicker PickerOf(Control field) => Find<CalendarDatePicker>(field, "DatePicker");
    private static TextBox BoxOf(Control field) => Find<TextBox>(PickerOf(field), "PART_TextBox");

    private static (DateTimeField Field, Window Window) Show(Action<DateTimeField>? configure = null)
    {
        var field = new DateTimeField { SelectedDate = Date, Hour = 10, Minute = 30 };
        configure?.Invoke(field);
        var window = new Window { Content = field, Width = 500, Height = 300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (field, window);
    }

    /// <summary>What the Tab key does: the date picker gets the focus by keyboard and passes it to its text box, selecting the date.</summary>
    private static TextBox TabIn(Control field)
    {
        PickerOf(field).Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        return BoxOf(field);
    }

    /// <summary>The text input that the system sends (as macOS does after the Tab key), or what the user types, one piece at a time.</summary>
    private static void Input(Window window, string text)
    {
        window.KeyTextInput(text);
        Dispatcher.UIThread.RunJobs();
    }

    private static void TypeText(Window window, string text)
    {
        foreach (var c in text) Input(window, c.ToString());
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var physical = key == Key.Tab ? PhysicalKey.Tab : PhysicalKey.None;
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    public static TheoryData<string> StrayCharacters => new()
    {
        "\t",       // the Tab character
        "\u0019",   // what Shift+Tab sends
        "\u0001", "\u001b", "\u007f", "\r", "\n",
    };

    // ── The field alone ──────────────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(StrayCharacters))]
    public Task AControlCharacter_AfterTabbingIn_ChangesNothing(string stray) => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = TabIn(field);
        Assert.Equal((0, 10), (box.SelectionStart, box.SelectionEnd));   // the whole date is selected

        Input(window, stray);

        Assert.Equal("20.11.2026", box.Text);
        Assert.Equal((0, 10), (box.SelectionStart, box.SelectionEnd));   // and it still is
        Assert.Equal(Date, field.SelectedDate);
        Assert.True(box.IsFocused);
        return Task.CompletedTask;
    });

    [Theory]
    [MemberData(nameof(StrayCharacters))]
    public Task AfterAControlCharacter_ATypedDate_ReplacesTheSelectedOne_AndStaysAfterLeaving(string stray) => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = TabIn(field);
        Input(window, stray);

        TypeText(window, "15.03.2024");

        Assert.Equal("15.03.2024", box.Text);
        Assert.Equal(new DateTime(2024, 3, 15), field.SelectedDate);   // taken over at once, as before (#49)

        Press(window, Key.Tab);   // on to the hour box

        Assert.False(box.IsFocused);
        Assert.Equal("15.03.2024", box.Text);
        Assert.Equal(new DateTime(2024, 3, 15), field.SelectedDate);
        Assert.Equal(new DateTime(2024, 3, 15), PickerOf(field).SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheDateStaysTheSecondTimeToo_AfterGoingBackWithShiftTab() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = TabIn(field);
        Input(window, "\t");
        TypeText(window, "15.03.2024");
        Press(window, Key.Tab);

        Press(window, Key.Tab, RawInputModifiers.Shift);   // back into the date field: the date is selected, nothing inserted
        Input(window, "\u0019");
        Assert.True(box.IsFocused);
        Assert.Equal("15.03.2024", box.Text);
        Assert.Equal((0, 10), (box.SelectionStart, box.SelectionEnd));

        TypeText(window, "10.12.2026");
        Press(window, Key.Tab);

        Assert.Equal(new DateTime(2026, 12, 10), field.SelectedDate);
        Assert.Equal("10.12.2026", box.Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ControlCharacters_AmongTheTypedOnes_AreIgnored() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = TabIn(field);

        TypeText(window, "1");
        Input(window, "\t");
        TypeText(window, "5.");
        Input(window, "\u0019");
        TypeText(window, "03.2024");

        Assert.Equal("15.03.2024", box.Text);
        Assert.Equal(new DateTime(2024, 3, 15), field.SelectedDate);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("5\t")]
    [InlineData("\t5")]
    [InlineData("5\n5")]
    public Task ATextInputThatHoldsAControlCharacter_IsIgnoredWhole(string text) => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = TabIn(field);

        Input(window, text);

        Assert.Equal("20.11.2026", box.Text);
        Assert.Equal(Date, field.SelectedDate);
        return Task.CompletedTask;
    });

    // ── Ordinary characters are typed as before ────────────────────────────────────────

    [Fact]
    public Task Digits_AndDots_AreTyped_AsBefore() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = TabIn(field);

        TypeText(window, "24.12.2026");

        Assert.Equal("24.12.2026", box.Text);
        Assert.Equal(new DateTime(2026, 12, 24), field.SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Letters_AndOtherCharacters_StillArrive_AndChangeNothingUntilTheTextIsADate() => UiTest.Run(() =>
    {
        var (field, window) = Show();
        var box = TabIn(field);

        TypeText(window, "ab/ ž");

        Assert.Equal("ab/ ž", box.Text);
        Assert.Equal(Date, field.SelectedDate);
        return Task.CompletedTask;
    });

    [Fact]
    public Task WhereTheDateMayBeCleared_TheControlCharacterDoesNotCountAsText() => UiTest.Run(() =>
    {
        var (field, window) = Show(f => f.CanClearDate = true);
        var box = TabIn(field);

        Input(window, "\t");

        Assert.Equal("20.11.2026", box.Text);
        Assert.Equal(Date, field.SelectedDate);   // the date is not cleared, and no clear button appears for a box that only holds a date
        return Task.CompletedTask;
    });

    // ── In the transaction dialog ────────────────────────────────────────────────────────

    private static AddEditTransactionViewModel DialogVm(Transaction? edit = null) => new(
        Guid.NewGuid(), "EUR", () => { }, new FakeTransactionAgent(), new FakeCurrencyAgent([Eur]), new FakeCategoryAgent([]),
        editTransaction: edit, counterpartyAgent: new FakeCounterpartyAgent([]), tagAgent: new FakeTagAgent([]));

    private static (AddEditTransactionView View, Window Window, DateTimeField Field) ShowDialog(AddEditTransactionViewModel vm)
    {
        var view = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 600, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, window, Find<DateTimeField>(view, "TransactionDateTime"));
    }

    private static Transaction Existing() => new()
    {
        Id = Guid.CreateVersion7(), AccountId = Guid.NewGuid(), Type = TransactionType.Expense,
        Amount = 40m, ConvertedAmount = 40m, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m,
        IsDebit = true, Description = "dinner", TransactionDate = new DateTimeOffset(2026, 3, 14, 9, 30, 0, TimeSpan.Zero),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    [Theory]
    [InlineData("\t")]
    [InlineData("\u0019")]
    public Task InTheEditDialog_ATypedDate_AfterTheTabCharacter_EnablesSave_AndStaysAfterLeaving(string stray) => UiTest.Run(async () =>
    {
        var vm = DialogVm(Existing());
        await vm.LoadAsync();
        var (_, window, field) = ShowDialog(vm);
        var original = vm.SelectedDate;
        Assert.False(vm.SaveCommand.CanExecute(null));
        var box = TabIn(field);
        Assert.Equal(original?.ToString("dd.MM.yyyy"), box.Text);

        Input(window, stray);
        Assert.Equal(original?.ToString("dd.MM.yyyy"), box.Text);   // nothing was inserted
        TypeText(window, "10.12.2026");

        Assert.Equal(new DateTime(2026, 12, 10), vm.SelectedDate);
        Assert.True(vm.SaveCommand.CanExecute(null));   // at once, before the field is left

        Press(window, Key.Tab);

        Assert.Equal(new DateTime(2026, 12, 10), vm.SelectedDate);
        Assert.Equal("10.12.2026", box.Text);
        Assert.True(vm.SaveCommand.CanExecute(null));
    });

    [Fact]
    public Task InTheAddDialog_ATypedDate_AfterTheTabCharacter_StaysAfterLeaving() => UiTest.Run(async () =>
    {
        var vm = DialogVm();
        await vm.LoadAsync();
        var (_, window, field) = ShowDialog(vm);
        var box = TabIn(field);

        Input(window, "\t");
        TypeText(window, "10.12.2025");
        Press(window, Key.Tab);

        Assert.Equal(new DateTime(2025, 12, 10), vm.SelectedDate);
        Assert.Equal("10.12.2025", box.Text);
    });

    // ── In the filters ───────────────────────────────────────────────────────────────────

    private static async Task<(TransactionListView View, TransactionListViewModel Vm, Window Window)> ShowFiltersAsync(TestDatabase db)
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
        return (view, vm, window);
    }

    [Theory]
    [InlineData("FromField")]
    [InlineData("ToField")]
    public Task InTheFilters_ATypedDate_AfterTheTabCharacter_IsTakenOver_AndStays(string name) => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm, window) = await ShowFiltersAsync(db);
        var field = Find<DateTimeField>(view, name);
        var box = TabIn(field);

        Input(window, "\t");
        Assert.Equal("", box.Text);   // there was no date, and the character did not become the text
        TypeText(window, "10.11.2026");
        Press(window, Key.Tab);

        var taken = name == "FromField" ? vm.FromDate : vm.ToDate;
        Assert.Equal(new DateTime(2026, 11, 10), taken);
        Assert.Equal("10.11.2026", box.Text);
    });

    [Fact]
    public Task InTheFilters_AControlCharacter_DoesNotClearADate() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm, window) = await ShowFiltersAsync(db);
        vm.FromDate = new DateTime(2026, 5, 1);
        Dispatcher.UIThread.RunJobs();
        var field = Find<DateTimeField>(view, "FromField");
        var box = TabIn(field);
        Assert.Equal("01.05.2026", box.Text);

        Input(window, "\t");

        Assert.Equal("01.05.2026", box.Text);
        Assert.Equal(new DateTime(2026, 5, 1), vm.FromDate);
    });
}
