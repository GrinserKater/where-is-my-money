using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The currency field of the transaction dialog (#75): it keeps its currency when it gets the focus (shown and selected, so the first
/// typed character replaces it) and opens the list only when the user types or presses the Down arrow. It used to empty its text at
/// every entry, which made the currency seem to vanish and opened the list at once.
/// </summary>
public class CurrencyFieldTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Swiss franc" };
    private static readonly Currency Pln = new() { Code = "PLN", Name = "Polish zloty" };
    private static readonly Currency Usd = new() { Code = "USD", Name = "US dollar" };
    private static readonly Currency[] All = [Eur, Chf, Pln, Usd];

    private static readonly string[] AllTexts = ["Euro — EUR", "Swiss franc — CHF", "Polish zloty — PLN", "US dollar — USD"];

    private sealed class Dialog(AddEditTransactionViewModel vm, Window window, AddEditTransactionView view, FakeTransactionAgent agent)
    {
        public AddEditTransactionViewModel Vm => vm;
        public Window Window => window;
        public FakeTransactionAgent Agent => agent;
        public AutoCompleteBox Box => view.GetVisualDescendants().OfType<AutoCompleteBox>().Single(c => c.Name == "CurrencyBox");
        public TextBox Text => Box.GetVisualDescendants().OfType<TextBox>().First();
        public NumericUpDown MinuteBox => view.GetVisualDescendants().OfType<NumericUpDown>().Single(c => c.Name == "MinuteBox");

        /// <summary>The texts of the list of suggestions as it is now (empty while the list was never shown).</summary>
        public List<string> Suggestions()
        {
            var popup = Box.GetVisualDescendants().OfType<Popup>().Single();
            var list = popup.Child?.GetVisualDescendants().OfType<ListBox>().FirstOrDefault();
            return list?.ItemsSource?.Cast<object>().Select(o => o.ToString()!).ToList() ?? [];
        }
    }

    private static async Task Settle()
    {
        for (var i = 0; i < 8; i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
    }

    private static async Task<Dialog> ShowAsync()
    {
        var agent = new FakeTransactionAgent();
        var vm = new AddEditTransactionViewModel(
            Guid.NewGuid(), "EUR", () => { }, agent, new FakeCurrencyAgent(All), new FakeCategoryAgent([]),
            counterpartyAgent: new FakeCounterpartyAgent([]), tagAgent: new FakeTagAgent([]));
        var view = new AddEditTransactionView { DataContext = vm };
        var window = new Window { Content = view, Width = 700, Height = 1300 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        await Settle();
        return new Dialog(vm, window, view, agent);
    }

    private static async Task TabIn(Dialog d)
    {
        d.Box.Focus(NavigationMethod.Tab);
        await Settle();
    }

    private static async Task Press(Dialog d, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        var physical = key switch { Key.Tab => PhysicalKey.Tab, Key.Escape => PhysicalKey.Escape, Key.Down => PhysicalKey.ArrowDown, Key.Enter => PhysicalKey.Enter, Key.Back => PhysicalKey.Backspace, _ => PhysicalKey.None };
        d.Window.KeyPress(key, modifiers, physical, null);
        d.Window.KeyRelease(key, modifiers, physical, null);
        await Settle();
    }

    private static async Task TypeText(Dialog d, string text)
    {
        foreach (var c in text)
        {
            d.Window.KeyTextInput(c.ToString());
            await Settle();
        }
    }

    // ── Entering the field ───────────────────────────────────────────────────────────────

    [Fact]
    public Task EnteringWithTab_KeepsTheCurrency_Shown_Selected_AndTheListClosed() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();

        await TabIn(d);

        Assert.Equal("Euro — EUR", d.Text.Text);
        Assert.Equal((0, "Euro — EUR".Length), (d.Text.SelectionStart, d.Text.SelectionEnd));   // all of it is selected
        Assert.False(d.Box.IsDropDownOpen);
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
        Assert.True(d.Text.IsFocused);
    });

    [Theory]
    [InlineData("\t")]
    [InlineData("\u0019")]
    [InlineData("\u0001")]
    public Task AControlCharacter_AfterTabbingIn_ChangesNothing(string stray) => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);

        d.Window.KeyTextInput(stray);   // what macOS sends after the Tab key, to the box that has just got the focus
        await Settle();

        Assert.Equal("Euro — EUR", d.Text.Text);
        Assert.Equal((0, "Euro — EUR".Length), (d.Text.SelectionStart, d.Text.SelectionEnd));
        Assert.False(d.Box.IsDropDownOpen);
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
        await TypeText(d, "pln");                       // and typing works at once
        Assert.Equal(["Polish zloty — PLN"], d.Suggestions());
    });

    [Theory]
    [InlineData("c\t")]
    [InlineData("\tc")]
    public Task ATextInputThatHoldsAControlCharacter_IsIgnoredWhole(string text) => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);

        d.Window.KeyTextInput(text);
        await Settle();

        Assert.Equal("Euro — EUR", d.Text.Text);
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
        Assert.False(d.Box.IsDropDownOpen);
    });

    [Fact]
    public Task EnteringWithTheKeyboardFromTheFieldBefore_DoesTheSame() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        d.MinuteBox.Focus(NavigationMethod.Tab);   // the time boxes are before the currency (the arrows under them come in between)
        await Settle();

        for (var i = 0; i < 8 && !d.Text.IsFocused; i++)
            await Press(d, Key.Tab);

        Assert.True(d.Text.IsFocused);
        Assert.Equal("Euro — EUR", d.Text.Text);
        Assert.False(d.Box.IsDropDownOpen);
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
    });

    [Fact]
    public Task EnteringWithShiftTab_DoesTheSame() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        // the keyboard moves back into the field: the control gets the focus by the Tab key (Shift+Tab is a Tab with a modifier)
        d.Box.Focus(NavigationMethod.Tab);
        await Settle();

        Assert.Equal("Euro — EUR", d.Text.Text);
        Assert.False(d.Box.IsDropDownOpen);
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
    });

    [Fact]
    public Task EnteringWithTheMouse_KeepsTheCurrency_AndTheListClosed() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        var point = d.Text.TranslatePoint(new Point(20, d.Text.Bounds.Height / 2), d.Window)!.Value;

        d.Window.MouseDown(point, MouseButton.Left);
        d.Window.MouseUp(point, MouseButton.Left);
        await Settle();

        Assert.True(d.Text.IsFocused);
        Assert.Equal("Euro — EUR", d.Text.Text);
        Assert.False(d.Box.IsDropDownOpen);
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
    });

    [Fact]
    public Task TheCurrency_IsNeverEmpty_WhileTheFieldHasTheFocus() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);

        Assert.NotNull(d.Vm.SelectedCurrency);

        await Press(d, Key.Tab);   // on, without a choice

        Assert.Equal(Eur, d.Vm.SelectedCurrency);
        Assert.Equal("Euro — EUR", d.Text.Text);
    });

    // ── Typing ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheFirstTypedCharacter_ReplacesTheSelectedCurrency_AndTheListOpens() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);

        await TypeText(d, "c");

        Assert.Equal("c", d.Text.Text);
        Assert.True(d.Box.IsDropDownOpen);
        Assert.Contains("Swiss franc — CHF", d.Suggestions());
    });

    [Theory]
    [InlineData("chf", "Swiss franc — CHF")]
    [InlineData("CHF", "Swiss franc — CHF")]
    [InlineData("fran", "Swiss franc — CHF")]
    [InlineData("ZLOT", "Polish zloty — PLN")]
    [InlineData("us d", "US dollar — USD")]
    [InlineData("pl", "Polish zloty — PLN")]
    public Task TheListShowsTheCurrenciesThatHoldTheTypedText_AnywhereInTheCodeOrTheName(string typed, string expected) => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);

        await TypeText(d, typed);

        Assert.True(d.Box.IsDropDownOpen);
        Assert.Equal([expected], d.Suggestions());
    });

    [Fact]
    public Task ATextThatMatchesNothing_ShowsNoList() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);

        await TypeText(d, "zzz");

        Assert.False(d.Box.IsDropDownOpen);
    });

    // ── The Down arrow, picking, Escape ──────────────────────────────────────────────────

    [Fact]
    public Task TheDownArrow_OpensTheListWithEveryCurrency() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);

        await Press(d, Key.Down);

        Assert.True(d.Box.IsDropDownOpen);
        Assert.Equal(AllTexts, d.Suggestions());
        Assert.Equal(Eur, d.Vm.SelectedCurrency);   // opening the list changes nothing
    });

    [Fact]
    public Task TypingAfterTheDownArrow_FiltersTheListAgain() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);
        await Press(d, Key.Down);
        Assert.Equal(AllTexts, d.Suggestions());

        await TypeText(d, "chf");

        Assert.True(d.Box.IsDropDownOpen);
        Assert.Equal(["Swiss franc — CHF"], d.Suggestions());
    });

    [Fact]
    public Task AnyChangeOfTheTextAfterTheDownArrow_NotOnlyTyping_FiltersTheListAgain() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);
        await Press(d, Key.Down);
        Assert.Equal(AllTexts, d.Suggestions());

        d.Text.Text = "Euro — EU";   // as Backspace, a paste or a cut change it
        await Settle();

        Assert.Equal(["Euro — EUR"], d.Suggestions());
    });

    [Fact]
    public Task TheDownArrowAfterTheListWasClosed_ShowsEveryCurrencyAgain_AndTypingFiltersAgain() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);
        await Press(d, Key.Down);
        d.Vm.CloseOpenSuggestions();                // as Escape does
        await Settle();
        Assert.False(d.Box.IsDropDownOpen);

        await TypeText(d, "pl");

        Assert.Equal(["Polish zloty — PLN"], d.Suggestions());   // typing filters, though the list was last opened by the arrow
        d.Vm.CloseOpenSuggestions();
        await Settle();

        await Press(d, Key.Down);

        Assert.True(d.Box.IsDropDownOpen);
        Assert.Equal(AllTexts, d.Suggestions());
    });

    [Fact]
    public Task PickingWithTheArrowsAndEnter_SetsTheCurrency_AndTheExchangeRateFollows() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        Assert.False(d.Vm.IsExchangeRateEnabled);   // the currency of the account
        await TabIn(d);
        await Press(d, Key.Down);              // opens the list
        await Press(d, Key.Down);              // on to the next one
        await Press(d, Key.Down);

        await Press(d, Key.Enter);

        Assert.False(d.Box.IsDropDownOpen);
        Assert.NotEqual(Eur, d.Vm.SelectedCurrency);
        Assert.Contains(d.Vm.SelectedCurrency, new[] { Chf, Pln, Usd });
        Assert.Equal(d.Vm.SelectedCurrency!.ToString(), d.Text.Text);
        Assert.True(d.Vm.IsExchangeRateEnabled);   // another currency than that of the account
    });

    [Fact]
    public Task PickingACurrency_FromTheTypedList_AndSaving_UsesIt() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);
        await TypeText(d, "chf");
        await Press(d, Key.Down);
        await Press(d, Key.Enter);
        Assert.Equal(Chf, d.Vm.SelectedCurrency);
        d.Vm.AmountText = "10";
        d.Vm.ExchangeRate = 0.9m;

        Assert.True(d.Vm.SaveCommand.CanExecute(null));
        await d.Vm.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(d.Agent.Added);
        Assert.Equal("CHF", saved.Currency.Code);
        Assert.Equal(9m, saved.ConvertedAmount);
    });

    [Theory]
    [InlineData("")]
    [InlineData("c")]
    [InlineData("chf")]
    public Task EscapeClosesTheListFirst_AndPutsTheCurrencyBack_ThroughTheViewModel(string typed) => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);
        if (typed.Length == 0) await Press(d, Key.Down); else await TypeText(d, typed);
        var open = d.Box.IsDropDownOpen;

        var closed = d.Vm.CloseOpenSuggestions();   // what Escape asks first (the dialog closes only when nothing was open)
        await Settle();

        Assert.Equal(open, closed);
        Assert.False(d.Box.IsDropDownOpen);
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
        Assert.Equal("Euro — EUR", d.Text.Text);
    });

    [Fact]
    public Task WithNothingOpen_EscapeAsksNothingOfTheCurrencyBox() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);

        Assert.False(d.Vm.CloseOpenSuggestions());
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
    });

    // ── Leaving the field ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("zzz")]
    [InlineData("chf")]
    [InlineData("c")]
    public Task LeavingWithoutAChoice_KeepsTheCurrency_AlsoAfterTyping(string typed) => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);
        await TypeText(d, typed);

        await Press(d, Key.Tab);

        Assert.False(d.Text.IsFocused);
        Assert.Equal(Eur, d.Vm.SelectedCurrency);
        Assert.Equal("Euro — EUR", d.Text.Text);   // the field is never left empty or with a text that is no currency
        Assert.False(d.Box.IsDropDownOpen);
    });

    [Fact]
    public Task ACurrencyThatWasPicked_StaysAfterLeaving() => UiTest.Run(async () =>
    {
        var d = await ShowAsync();
        await TabIn(d);
        await TypeText(d, "pln");
        await Press(d, Key.Down);
        await Press(d, Key.Enter);

        await Press(d, Key.Tab);

        Assert.Equal(Pln, d.Vm.SelectedCurrency);
        Assert.Equal("Polish zloty — PLN", d.Text.Text);
    });

    // ── Escape, in the main window ───────────────────────────────────────────────────────

    [Fact]
    public Task Escape_ClosesTheList_AndKeepsTheCurrency_AndTheDialog_ThenTheDialogCloses() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        db.Context.Add(new CurrencyEntity { Code = "CHF", Name = "Swiss franc" });
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var row = vm.Groups.SelectMany(g => g.Accounts).First(a => a.Id == db.AccountId);
        await vm.AddTransactionToAccountCommand.ExecuteAsync(row);
        await Settle();
        var dialog = Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);
        var box  = window.GetVisualDescendants().OfType<AutoCompleteBox>().Single(c => c.Name == "CurrencyBox");
        var text = box.GetVisualDescendants().OfType<TextBox>().First();
        box.Focus(NavigationMethod.Tab);
        await Settle();
        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        await Settle();
        Assert.True(box.IsDropDownOpen);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle();

        Assert.False(box.IsDropDownOpen);
        Assert.Same(dialog, vm.ActiveOverlay);          // the first Escape closed the list only
        Assert.Equal("EUR", dialog.SelectedCurrency?.Code);
        Assert.Equal("Euro — EUR", text.Text);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        await Settle();

        Assert.Null(vm.ActiveOverlay);                  // the second one closes the dialog, as before
    });
}
