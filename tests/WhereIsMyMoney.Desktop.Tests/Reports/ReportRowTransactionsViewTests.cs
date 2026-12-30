using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The transactions of a row of a report as the user sees them (#24): the click on a row, the window, the pages, Escape.</summary>
public class ReportRowTransactionsViewTests
{
    private static async Task<(MainWindow Window, MainViewModel Vm)> ShowReportAsync(TestDatabase db)
    {
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());   // the test application has none of the real one's data templates
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static List<T> All<T>(Visual root, string? name = null) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Where(c => name is null || c.Name == name).ToList();

    private static bool Visible<T>(Visual root, string name) where T : Control => All<T>(root, name).Any(c => c.IsEffectivelyVisible);

    private static Button RowButton(MainWindow window, string name) =>
        All<Button>(window).Where(b => b.Classes.Contains("tileRowButton"))
            .Single(b => All<TextBlock>(b).Any(t => t.Classes.Contains("tileRowName") && t.Text == name));

    private static void Click(Window window, Control control)
    {
        var center = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(center);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void PressEscape(Window window)
    {
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<ReportRowTransactionsView> ListAsync(MainWindow window, MainViewModel vm)
    {
        await vm.ReportRowTask;
        Dispatcher.UIThread.RunJobs();
        return All<ReportRowTransactionsView>(window).Single();
    }

    // ── The click on a row, and the window over the report ──────────────────────────────

    [Fact]
    public Task AClickOnARowOfTheReport_OpensTheWindowWithItsTransactions_OverTheReport() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        var food     = await db.AddCategoryAsync("Food");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        await db.AddTransactionAsync(categoryId: gifts.Id);
        await db.AddTransactionAsync(categoryId: food.Id);
        var (window, vm) = await ShowReportAsync(db);
        Assert.Empty(All<ReportRowTransactionsView>(window));

        Click(window, RowButton(window, "Gifts"));
        var list = await ListAsync(window, vm);

        Assert.Equal("Gifts", All<TextBlock>(list, "TitleText").Single().Text);
        Assert.Equal($"Drain · By category · {((DrainByCategoryViewModel)vm.CurrentPage!).PeriodText}", All<TextBlock>(list, "SubtitleText").Single().Text);
        Assert.StartsWith("2 transactions · ", All<TextBlock>(list, "SummaryText").Single().Text);
        Assert.Equal(2, All<Border>(list).Count(b => b.Classes.Contains("txRow")));
        Assert.True(Visible<TextBlock>(list, "RowAccountText"));
        Assert.All(All<TextBlock>(list, "RowAccountText"), t => Assert.Equal("Main", t.Text));
        Assert.False(Visible<TextBlock>(list, "LoadingText"));
        Assert.False(Visible<TextBlock>(list, "ErrorText"));
        Assert.False(Visible<TextBlock>(list, "EmptyText"));
        Assert.False(Visible<Button>(list, "ShowMoreButton"));
        Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);   // the report stays under the window
    });

    [Fact]
    public Task TheRowsOfTheWindow_HaveNoMenuToEditOrDelete() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        var (window, vm) = await ShowReportAsync(db);

        Click(window, RowButton(window, "Gifts"));
        var list = await ListAsync(window, vm);

        var rows = All<Border>(list).Where(b => b.Classes.Contains("txRow")).ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Null(r.ContextMenu));
        Assert.DoesNotContain(All<TextBlock>(list), t => t.Text == "···" && t.IsEffectivelyVisible);
    });

    [Fact]
    public Task Escape_ClosesTheWindow_AndTheReportStays() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        var (window, vm) = await ShowReportAsync(db);
        Click(window, RowButton(window, "Gifts"));
        await ListAsync(window, vm);

        PressEscape(window);

        Assert.Null(vm.ActiveOverlay);
        Assert.DoesNotContain(All<ReportRowTransactionsView>(window), v => v.IsEffectivelyVisible);
        Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
    });

    [Fact]
    public Task TheCloseButton_ClosesTheWindow() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        var (window, vm) = await ShowReportAsync(db);
        Click(window, RowButton(window, "Gifts"));
        var list = await ListAsync(window, vm);

        Click(window, All<Button>(list, "CloseButton").Single());

        Assert.Null(vm.ActiveOverlay);
    });

    [Fact]
    public Task TheWindowCanBeOpenedAgainAfterItWasClosed() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        var (window, vm) = await ShowReportAsync(db);
        Click(window, RowButton(window, "Gifts"));
        await ListAsync(window, vm);
        PressEscape(window);

        Click(window, RowButton(window, "Gifts"));
        var list = await ListAsync(window, vm);

        Assert.Single(All<Border>(list), b => b.Classes.Contains("txRow"));
    });

    // ── The window itself: pages, errors, an empty row ──────────────────────────────────

    private static Transaction Tx(int i) => new()
    {
        Id                  = Guid.CreateVersion7(),
        AccountId           = Guid.CreateVersion7(),
        Type                = TransactionType.Expense,
        Amount              = i,
        ConvertedAmount     = i,
        AccountCurrencyCode = "CHF",
        IsDebit             = true,
        TransactionDate     = new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero),
    };

    private static async Task<(ReportRowTransactionsView View, ReportRowTransactionsViewModel Vm, Window Window)> ShowListAsync(FakeReportAgent agent)
    {
        var request = new ReportRowRequest(
            "Drain · By category", "This month", new ReportFilter(ReportPeriod.AllTime), TransactionType.Expense,
            ReportRowKind.Category, "CHF", null, "Gifts", false);
        var vm     = new ReportRowTransactionsViewModel(
            request, agent, new FakeCategoryAgent([]), new FakeCounterpartyAgent([]), new FakeTagAgent([]), _ => null, () => { });
        var view   = new ReportRowTransactionsView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        Dispatcher.UIThread.RunJobs();
        return (view, vm, window);
    }

    [Fact]
    public Task ShowMore_IsOnlyThereWhileThereAreMoreTransactions_AndAddsThem() => UiTest.Run(async () =>
    {
        var size  = ReportRowTransactionsViewModel.PageSize;
        var agent = new FakeReportAgent { RowTransactions = Enumerable.Range(1, size + 20).Select(Tx).ToList() };
        var (view, vm, window) = await ShowListAsync(agent);

        Assert.True(Visible<Button>(view, "ShowMoreButton"));
        Assert.StartsWith($"{size + 20} transactions · ", All<TextBlock>(view, "SummaryText").Single().Text);

        Click(window, All<Button>(view, "ShowMoreButton").Single());
        await Task.Delay(50);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(size + 20, vm.Rows.Count);
        Assert.False(Visible<Button>(view, "ShowMoreButton"));
    });

    [Fact]
    public Task WhenTheTransactionsCannotBeRead_TheWindowSaysSo() => UiTest.Run(async () =>
    {
        var (view, _, _) = await ShowListAsync(new FakeReportAgent { RowTransactions = [Tx(1)], FailRows = true });

        Assert.True(Visible<TextBlock>(view, "ErrorText"));
        Assert.False(Visible<TextBlock>(view, "EmptyText"));
        Assert.False(Visible<TextBlock>(view, "SummaryText"));
        Assert.True(Visible<Button>(view, "CloseButton"));
    });

    [Fact]
    public Task ARowWithNoTransactions_SaysSo() => UiTest.Run(async () =>
    {
        var (view, _, _) = await ShowListAsync(new FakeReportAgent());

        Assert.True(Visible<TextBlock>(view, "EmptyText"));
        Assert.False(Visible<TextBlock>(view, "ErrorText"));
        Assert.False(Visible<TextBlock>(view, "LoadingText"));
    });

    [Fact]
    public Task BeforeTheFirstAnswer_TheWindowSaysItIsLoading() => UiTest.Run(() =>
    {
        var request = new ReportRowRequest(
            "Drain · By category", "This month", new ReportFilter(ReportPeriod.AllTime), TransactionType.Expense,
            ReportRowKind.Category, "CHF", null, "Gifts", false);
        var vm     = new ReportRowTransactionsViewModel(
            request, new FakeReportAgent(), new FakeCategoryAgent([]), new FakeCounterpartyAgent([]), new FakeTagAgent([]), _ => null, () => { });
        var view   = new ReportRowTransactionsView { DataContext = vm };
        var window = new Window { Content = view, Width = 900, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.True(Visible<TextBlock>(view, "LoadingText"));
        Assert.False(Visible<TextBlock>(view, "EmptyText"));
        return Task.CompletedTask;
    });

    // ── The rows of a report ────────────────────────────────────────────────────────────

    [Fact]
    public Task ARowOfAReportThatNoOneListensTo_IsAButtonThatCanBePressed() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        var (window, _) = await ShowReportAsync(db);

        var button = RowButton(window, "Gifts");

        Assert.True(button.IsEffectivelyEnabled);
        Assert.NotNull(button.Command);
    });

    // ── The list of an account is as it was ─────────────────────────────────────────────

    [Fact]
    public Task TheRowsOfTheListOfAnAccount_StillHaveTheMenu_AndDoNotSayTheAccount() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await db.AddTransactionAsync();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.SelectAccountCommand.ExecuteAsync(vm.Groups.SelectMany(g => g.Accounts).First(a => a.Id == db.AccountId));
        Dispatcher.UIThread.RunJobs();

        var rows = All<Border>(window).Where(b => b.Classes.Contains("txRow")).ToList();

        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.NotNull(r.ContextMenu));
        Assert.False(Visible<TextBlock>(window, "RowAccountText"));
    });
}
