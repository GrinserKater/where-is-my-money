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
/// A dialog that has just opened must react to the keyboard at once: Escape closes it without a click into it first (#45).
/// The context menu that opened it used to keep the focus, and a key sent to it never reached the window.
/// </summary>
public class OverlayFocusTests
{
    private static async Task<(MainWindow Window, MainViewModel Vm, FakeFilePicker Picker)> ShowAsync(TestDatabase db)
    {
        var picker = new FakeFilePicker();
        var vm     = db.CreateMainViewModel(picker);
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());   // the test application has none of the real one's data templates
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var row = vm.Groups.SelectMany(g => g.Accounts).First(a => a.Id == db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        Dispatcher.UIThread.RunJobs();
        return (window, vm, picker);
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void PressEscape(MainWindow window) => Press(window, Key.Escape, PhysicalKey.Escape);

    /// <summary>Opens the context menu of a control and chooses an item with the mouse, as the user does.</summary>
    private static void ChooseFromContextMenu(MainWindow window, Control owner, string header)
    {
        var menu = owner.ContextMenu!;
        menu.Open(owner);
        Dispatcher.UIThread.RunJobs();

        var item   = menu.Items.OfType<MenuItem>().Single(m => (string?)m.Header == header);
        var center = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value;
        window.MouseMove(center);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Control TransactionRow(MainWindow window) =>
        window.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("txRow") && b.ContextMenu is not null);

    private static Control AccountWithMenu(MainWindow window, string header) =>
        window.GetVisualDescendants().OfType<Control>()
            .First(c => c.ContextMenu is { } m && m.Items.OfType<MenuItem>().Any(i => (string?)i.Header == header));

    private static async Task WaitForOverlayAsync(MainViewModel vm)
    {
        for (var i = 0; i < 100 && vm.ActiveOverlay is null; i++)
        {
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.NotNull(vm.ActiveOverlay);
    }

    /// <summary>What the platform does when the window becomes the active one again (for example after a menu has closed).</summary>
    private static void RaiseActivated(MainWindow window) =>
        typeof(WindowBase).GetMethod("HandleActivated", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(window, null);

    private static IInputElement? Focused(MainWindow window) => window.FocusManager?.GetFocusedElement();

    private static Control Host(MainWindow window) =>
        window.GetVisualDescendants().OfType<ContentControl>().Single(c => c.Name == "OverlayHost");

    // ── Escape right after the dialog opened ─────────────────────────────────────────────

    [Fact]
    public Task Escape_ClosesTheEditDialog_OpenedFromTheContextMenuOfATransaction() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var (window, vm, _) = await ShowAsync(db);

        ChooseFromContextMenu(window, TransactionRow(window), "Edit transaction");
        await WaitForOverlayAsync(vm);
        Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);

        PressEscape(window);

        Assert.Null(vm.ActiveOverlay);
    });

    [Fact]
    public Task Escape_ClosesTheDeleteConfirmation_OpenedFromTheContextMenuOfATransaction() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var (window, vm, _) = await ShowAsync(db);

        ChooseFromContextMenu(window, TransactionRow(window), "Delete transaction");
        await WaitForOverlayAsync(vm);
        Assert.IsType<ConfirmDeleteTransactionViewModel>(vm.ActiveOverlay);

        PressEscape(window);

        Assert.Null(vm.ActiveOverlay);
    });

    [Fact]
    public Task Escape_ClosesTheNewTransactionDialog_OpenedFromTheContextMenuOfAnAccount() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm, _) = await ShowAsync(db);

        ChooseFromContextMenu(window, AccountWithMenu(window, "Add transaction…"), "Add transaction…");
        await WaitForOverlayAsync(vm);
        Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);

        PressEscape(window);

        Assert.Null(vm.ActiveOverlay);
    });

    [Fact]
    public Task Escape_ClosesTheDialog_OpenedWithTheAddButton() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm, _) = await ShowAsync(db);
        var page = Assert.IsType<TransactionListViewModel>(vm.CurrentPage);

        await page.OpenAddTransactionCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<AddEditTransactionViewModel>(vm.ActiveOverlay);

        PressEscape(window);

        Assert.Null(vm.ActiveOverlay);
    });

    // ── Where the focus is ───────────────────────────────────────────────────────────────

    [Fact]
    public Task TheTransactionDialog_FocusesItsAmountField_WithoutSelectingTheText() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var (window, vm, _) = await ShowAsync(db);

        ChooseFromContextMenu(window, TransactionRow(window), "Edit transaction");
        await WaitForOverlayAsync(vm);
        Dispatcher.UIThread.RunJobs();

        var amount = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AmountBox");
        Assert.Same(amount, Focused(window));
        Assert.Equal(amount.SelectionStart, amount.SelectionEnd);
    });

    [Fact]
    public Task TheNewTransactionDialog_FocusesItsAmountField_AlsoWhenOpenedWithTheAddButton() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm, _) = await ShowAsync(db);

        await Assert.IsType<TransactionListViewModel>(vm.CurrentPage).OpenAddTransactionCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        var amount = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AmountBox");
        Assert.Same(amount, Focused(window));
    });

    [Fact]
    public Task ADialogWithoutATextField_FocusesTheDialogItself() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var (window, vm, _) = await ShowAsync(db);

        ChooseFromContextMenu(window, TransactionRow(window), "Delete transaction");
        await WaitForOverlayAsync(vm);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(Host(window), Focused(window));
    });

    [Fact]
    public Task TheDialogOfTheImport_FocusesItsBox_AndEscapeClosesIt() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm, _) = await ShowAsync(db);
        var row = vm.Groups.SelectMany(g => g.Accounts).First(a => a.Id == db.AccountId);

        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(row);
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<ImportInputViewModel>(vm.ActiveOverlay);
        var box = Host(window).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "InputBox");
        Assert.Same(box, Focused(window));

        PressEscape(window);

        Assert.Null(vm.ActiveOverlay);
    });

    [Fact]
    public Task TheImportPreview_FocusesTheDialogItself_AndEscapeClosesIt() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm, picker) = await ShowAsync(db);
        picker.File = new Services.PickedFile("orders.json",
            """[{"Type":"Expense","Timestamp":"2026-03-14 09:30","Total":25,"TransactionCurrency":"EUR","AccountCurrency":"EUR"}]""", null);
        var row = vm.Groups.SelectMany(g => g.Accounts).First(a => a.Id == db.AccountId);
        await vm.ImportTransactionsToAccountCommand.ExecuteAsync(row);
        var input = Assert.IsType<ImportInputViewModel>(vm.ActiveOverlay);
        await input.FromFileCommand.ExecuteAsync(null);

        await input.InspectCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<ImportTransactionsViewModel>(vm.ActiveOverlay);
        Assert.Same(Host(window), Focused(window));

        PressEscape(window);

        Assert.Null(vm.ActiveOverlay);
    });

    [Fact]
    public Task AFieldTheUserChoseInsideTheDialog_KeepsTheFocus_WhenTheWindowIsActivatedAgain() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm, _) = await ShowAsync(db);
        await Assert.IsType<TransactionListViewModel>(vm.CurrentPage).OpenAddTransactionCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        var other = Host(window).GetVisualDescendants().OfType<TextBox>()
            .First(t => t.Name != "AmountBox" && t.Focusable && t.IsEffectivelyVisible && t.IsEffectivelyEnabled);
        Assert.True(other.Focus());

        RaiseActivated(window);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(other, Focused(window));
    });

    [Fact]
    public Task ADialogWithOnlyHiddenTextFields_FocusesTheDialogItself() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm, _) = await ShowAsync(db);

        vm.OpenCategoriesCommand.Execute(null);
        await WaitForOverlayAsync(vm);
        Dispatcher.UIThread.RunJobs();

        Assert.IsType<CategoryManagementViewModel>(vm.ActiveOverlay);
        Assert.Same(Host(window), Focused(window));
    });

    [Fact]
    public Task WhenTheWindowIsActivatedAgain_TheFocusGoesBackIntoTheOpenDialog() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (window, vm, _) = await ShowAsync(db);
        await Assert.IsType<TransactionListViewModel>(vm.CurrentPage).OpenAddTransactionCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        var amount = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AmountBox");
        Assert.Same(amount, Focused(window));

        window.FocusManager!.Focus(null);   // the focus is lost, e.g. to a closing menu
        Assert.Null(Focused(window));
        RaiseActivated(window);
        Dispatcher.UIThread.RunJobs();

        Assert.Same(amount, Focused(window));
    });

    // ── After the dialog is closed ───────────────────────────────────────────────────────

    [Fact]
    public Task AfterTheDialogCloses_TheFocusIsNotLeftInIt_AndTheShortcutsOfTheWindowWork() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var (window, vm, _) = await ShowAsync(db);
        ChooseFromContextMenu(window, TransactionRow(window), "Edit transaction");
        await WaitForOverlayAsync(vm);
        Dispatcher.UIThread.RunJobs();

        PressEscape(window);
        Assert.Null(vm.ActiveOverlay);

        var focused = Focused(window) as Visual;
        Assert.True(focused is null || !Host(window).IsVisualAncestorOf(focused));

        Press(window, Key.F, PhysicalKey.F, RawInputModifiers.Control);
        var search = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SearchBox");
        Assert.Same(search, Focused(window));
    });
}
