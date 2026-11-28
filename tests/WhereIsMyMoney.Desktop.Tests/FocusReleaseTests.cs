using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// A text field of the main window that has the focus (the search box after Cmd/Ctrl+F) lets go of it on Escape and on a
/// click outside any field (#47). Before, the cursor stayed in the field and the user could not leave it.
/// </summary>
public class FocusReleaseTests
{
    private static async Task<(MainWindow Window, MainViewModel Vm)> ShowAsync(TestDatabase db)
    {
        var vm = db.CreateMainViewModel(new FakeFilePicker());
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());   // the test application has none of the real one's data templates
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var row = vm.Groups.SelectMany(g => g.Accounts).First(a => a.Id == db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(MainWindow window, Point point)
    {
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(MainWindow window, Control control) =>
        Click(window, control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value);

    private static IInputElement? Focused(MainWindow window) => window.FocusManager?.GetFocusedElement();

    private static TextBox SearchBox(MainWindow window) =>
        window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SearchBox");

    private static Control TransactionRow(MainWindow window) =>
        window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("txRow") && b.ContextMenu is not null);

    /// <summary>Cmd/Ctrl+F: the cursor goes to the search box, which the test then fills.</summary>
    private static TextBox FocusSearch(MainWindow window, string text = "coffee")
    {
        Press(window, Key.F, PhysicalKey.F, RawInputModifiers.Control);
        var search = SearchBox(window);
        Assert.True(search.IsFocused, "Ctrl+F has to put the focus in the search box");
        search.Text = text;
        Dispatcher.UIThread.RunJobs();
        return search;
    }

    /// <summary>
    /// A spot of the window in the given part (the accounts panel on the left, the transaction page on the right) where
    /// nothing can take the focus: only the container of the whole window content may, which is not what the user sees.
    /// </summary>
    private static Point EmptySpot(MainWindow window, bool leftPanel)
    {
        var from = leftPanel ? 0.0 : 280.0;
        var to   = leftPanel ? 250.0 : window.Bounds.Width - 4;
        for (var y = 4.0; y < window.Bounds.Height - 4; y += 6)
        for (var x = from; x < to; x += 6)
        {
            var point = new Point(x, y);
            if (window.InputHitTest(point) is not Visual hit) continue;

            var inert = new[] { hit }.Concat(hit.GetVisualAncestors()).All(v =>
                v is not InputElement e
                || ReferenceEquals(e, window) || e.Name is "WindowRoot" or "DragHandleArea"
                || !(e.Focusable && e.IsEffectivelyEnabled));
            var inPopup = !ReferenceEquals(TopLevel.GetTopLevel(hit), window);
            if (inert && !inPopup) return point;
        }
        throw new InvalidOperationException("no empty spot found");
    }

    // ── Escape in the search box ─────────────────────────────────────────────────────────

    [Fact]
    public Task Escape_ReleasesTheFocusOfTheSearchBox_AndKeepsWhatIsTyped() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm) = await ShowAsync(db);
        var search = FocusSearch(window);

        Press(window, Key.Escape, PhysicalKey.Escape);

        Assert.False(search.IsFocused);
        Assert.IsNotType<TextBox>(Focused(window));
        Assert.Equal("coffee", search.Text);
        Assert.Equal("coffee", ((TransactionListViewModel)vm.CurrentPage!).SearchText);
    });

    [Fact]
    public Task CtrlF_AfterEscape_PutsTheCursorBackInTheSearchBox_WithTheTextSelected() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, _) = await ShowAsync(db);
        var search = FocusSearch(window);
        Press(window, Key.Escape, PhysicalKey.Escape);

        Press(window, Key.F, PhysicalKey.F, RawInputModifiers.Control);

        Assert.True(search.IsFocused);
        Assert.Equal("coffee", search.SelectedText);
    });

    [Fact]
    public Task Escape_WhenNothingHasTheFocus_ChangesNothing() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm) = await ShowAsync(db);

        Press(window, Key.Escape, PhysicalKey.Escape);

        Assert.Null(vm.ActiveOverlay);
        Assert.IsNotType<TextBox>(Focused(window));
    });

    // ── A click outside a field ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AClickOnAnEmptySpot_ReleasesTheFocus(bool leftPanel) => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, _) = await ShowAsync(db);
        var search = FocusSearch(window);

        Click(window, EmptySpot(window, leftPanel));

        Assert.False(search.IsFocused);
        Assert.IsNotType<TextBox>(Focused(window));
        Assert.Equal("coffee", search.Text);
    });

    [Fact]
    public Task AClickOnARowOfATransaction_ReleasesTheFocus() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var (window, _) = await ShowAsync(db);
        var search = FocusSearch(window, "");

        Click(window, TransactionRow(window));

        Assert.False(search.IsFocused);
    });

    [Fact]
    public Task AClickOnAText_ReleasesTheFocus() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, _) = await ShowAsync(db);
        var search = FocusSearch(window);
        var text = window.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text) && t.Bounds.Width > 0
                        && t.GetVisualAncestors().OfType<InputElement>().All(a => !a.Focusable || a.Name == "WindowRoot"));

        Click(window, text);

        Assert.False(search.IsFocused);
    });

    [Fact]
    public Task AClickInTheSearchBoxItself_KeepsTheFocusThere() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, _) = await ShowAsync(db);
        var search = FocusSearch(window);

        Click(window, search);

        Assert.True(search.IsFocused);
    });

    [Fact]
    public Task AClickOnAnotherField_MovesTheFocusThere() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm) = await ShowAsync(db);
        var page = (TransactionListViewModel)vm.CurrentPage!;
        var search = FocusSearch(window);
        page.BeginEditBalanceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var balance = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible && t.Text == page.PendingBalanceText);

        Click(window, balance);

        Assert.False(search.IsFocused);
        Assert.True(balance.IsFocused);
    });

    [Fact]
    public Task AClickOnAButton_StillPressesIt() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm) = await ShowAsync(db);
        var search = FocusSearch(window);
        var add = window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Command is not null
            && b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Add"));

        Click(window, add);
        for (var i = 0; i < 100 && vm.ActiveOverlay is null; i++)
        {
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);
        Assert.False(search.IsFocused);
    });

    // ── The focus that is left ───────────────────────────────────────────────────────────

    [Fact]
    public Task TabNeverStopsOnTheContainerThatTakesTheFocus() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, _) = await ShowAsync(db);
        FocusSearch(window);
        Press(window, Key.Escape, PhysicalKey.Escape);   // the focus is now on whatever takes it

        var stops = new List<IInputElement?>();
        for (var i = 0; i < 60; i++)
        {
            Press(window, Key.Tab, PhysicalKey.Tab);
            stops.Add(Focused(window));
        }

        Assert.DoesNotContain(stops, s => s is Control { Name: "WindowRoot" });
        Assert.Contains(stops, s => s is not null);   // Tab still moves through the fields and the buttons
    });

    // ── Nothing else changes ─────────────────────────────────────────────────────────────

    [Fact]
    public Task Escape_InTheBalanceBox_StillCancelsTheEdit() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm) = await ShowAsync(db);
        var page = (TransactionListViewModel)vm.CurrentPage!;
        page.BeginEditBalanceCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var balance = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible && t.Text == page.PendingBalanceText);
        Assert.True(balance.Focus());

        Press(window, Key.Escape, PhysicalKey.Escape);

        Assert.False(page.IsEditingBalance);
    });

    [Fact]
    public Task Escape_InTheRenameBoxOfAGroup_StillCancelsTheRename() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm) = await ShowAsync(db);
        var group = vm.Groups.First();
        group.StartRenameCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(group.IsRenaming);
        var rename = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible && t.Text == group.RenameText);
        Assert.True(rename.Focus());

        Press(window, Key.Escape, PhysicalKey.Escape);

        Assert.False(group.IsRenaming);
    });

    [Fact]
    public Task Escape_StillClosesADialog() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm) = await ShowAsync(db);
        var page = (TransactionListViewModel)vm.CurrentPage!;
        await page.OpenAddTransactionCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(vm.ActiveOverlay);

        Press(window, Key.Escape, PhysicalKey.Escape);

        Assert.Null(vm.ActiveOverlay);
    });

    [Fact]
    public Task AClickOnAnEmptySpotOfADialog_MovesTheFocusToTheDialogItself_AsSince45() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm) = await ShowAsync(db);
        var page = (TransactionListViewModel)vm.CurrentPage!;
        await page.OpenAddTransactionCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
        var host = window.GetVisualDescendants().OfType<ContentControl>().Single(c => c.Name == "OverlayHost");
        var title = host.GetVisualDescendants().OfType<TextBlock>().First(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text));

        Click(window, title);

        Assert.Same(host, Focused(window));
        Press(window, Key.Escape, PhysicalKey.Escape);
        Assert.Null(vm.ActiveOverlay);
    });

    [Fact]
    public Task TheUndoShortcut_WorksAfterTheFocusWasReleased() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var (window, vm) = await ShowAsync(db);
        var list = (TransactionListViewModel)vm.CurrentPage!;
        list.RequestDeleteTransactionCommand.Execute(list.Transactions.Single());
        ((ConfirmDeleteTransactionViewModel)vm.ActiveOverlay!).ConfirmCommand.Execute(null);
        for (var i = 0; i < 100 && list.Transactions.Count > 0; i++)
            await Task.Delay(20);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(list.Transactions);
        FocusSearch(window, "");
        Press(window, Key.Escape, PhysicalKey.Escape);

        Press(window, Key.Z, PhysicalKey.Z, RawInputModifiers.Meta);
        for (var i = 0; i < 100 && list.Transactions.Count == 0; i++)
        {
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Single(list.Transactions);
    });
}
