using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The list of transactions of an account (#71) is virtualized: only the rows that are visible (and a few more) exist as controls,
/// however many transactions the account has. Every transaction used to be a row of about 20 controls, which made the window slow
/// with thousands of transactions.
/// </summary>
public class TransactionListVirtualizationTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    /// <summary>The oldest transaction is "Row 00000", the newest "Row {count-1}" (the list shows the newest first).</summary>
    private static async Task<(TransactionListView View, TransactionListViewModel Vm)> ShowAsync(TestDatabase db, int count)
    {
        var start = new DateTimeOffset(2020, 1, 1, 8, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < count; i++)
        {
            var date = start.AddHours(i * 5);
            db.Context.Add(new TransactionEntity
            {
                Id = Guid.CreateVersion7(), AccountId = db.AccountId, Type = i % 7 == 0 ? "Income" : "Expense",
                Amount = 10m + i % 50, ConvertedAmount = 10m + i % 50, CurrencyCode = "EUR", AccountCurrencyCode = "EUR",
                ExchangeRate = 1m, IsDebit = i % 7 != 0, TransactionDate = date, TransactionDateTicks = date.UtcTicks,
                CreatedAt = date, UpdatedAt = date, Description = $"Row {i:D5}", Note = i % 3 == 0 ? "a note" : null,
            });
        }
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();

        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]), showOverlay: _ => { });
        await vm.LoadAsync();
        var view   = new TransactionListView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Settle();
        return (view, vm);
    }

    /// <summary>Layout passes until the list stops changing (a virtualized list realizes its rows over a few passes).</summary>
    private static void Settle()
    {
        for (var i = 0; i < 6; i++)
            Dispatcher.UIThread.RunJobs();
    }

    private static List<Border> RowControls(Control view) =>
        view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("txRow")).ToList();

    private static List<string> Descriptions(Control view) =>
        view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("txRow"))
            .Select(b => ((TransactionRowViewModel)b.DataContext!).Description ?? string.Empty).ToList();

    private static ScrollViewer ScrollOf(Control view) =>
        view.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "TransactionScroll");

    // ── Only the visible rows exist ─────────────────────────────────────────────────────

    [Fact]
    public Task OnlyTheVisibleRows_ExistAsControls() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm) = await ShowAsync(db, 300);

        var rows = RowControls(view).Count;

        Assert.Equal(300, vm.Transactions.Count);
        Assert.InRange(rows, 5, 40);   // about 800 px of rows of about 60 px, and a few more
    });

    [Fact]
    public Task TheNumberOfRowControls_DoesNotDependOnTheNumberOfTransactions() => UiTest.Run(async () =>
    {
        using var small = new TestDatabase();
        var (smallView, _) = await ShowAsync(small, 300);
        var forSmall = RowControls(smallView).Count;

        using var big = new TestDatabase();
        var (bigView, bigVm) = await ShowAsync(big, 3000);
        var forBig = RowControls(bigView).Count;

        Assert.Equal(3000, bigVm.Transactions.Count);
        Assert.InRange(Math.Abs(forBig - forSmall), 0, 2);
    });

    [Fact]
    public Task TheControlsOfTheWindow_DoNotGrowWithTheTransactions() => UiTest.Run(async () =>
    {
        using var small = new TestDatabase();
        var (smallView, _) = await ShowAsync(small, 200);
        var forSmall = smallView.GetVisualDescendants().Count();

        using var big = new TestDatabase();
        var (bigView, _) = await ShowAsync(big, 2000);
        var forBig = bigView.GetVisualDescendants().Count();

        Assert.True(forBig < forSmall * 1.2, $"{forSmall} controls for 200 transactions, {forBig} for 2000");
    });

    // ── Scrolling ───────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheListStartsWithTheNewestTransaction() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, _) = await ShowAsync(db, 500);

        var shown = Descriptions(view);

        Assert.Equal("Row 00499", shown.First());
        Assert.DoesNotContain("Row 00000", shown);
    });

    [Fact]
    public Task ScrollingToTheEnd_ShowsTheOldestTransaction_AndBackToTheStart_TheNewest() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, _) = await ShowAsync(db, 500);
        var scroll = ScrollOf(view);

        scroll.ScrollToEnd();
        Settle();
        var atEnd = Descriptions(view);
        Assert.Contains("Row 00000", atEnd);
        Assert.DoesNotContain("Row 00499", atEnd);
        Assert.InRange(atEnd.Count, 5, 40);

        scroll.ScrollToHome();
        Settle();
        var atStart = Descriptions(view);
        Assert.Contains("Row 00499", atStart);
        Assert.DoesNotContain("Row 00000", atStart);
    });

    [Fact]
    public Task AScrolledList_ShowsTheRowsOfItsPlace_InTheMiddle() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, _) = await ShowAsync(db, 500);
        var scroll = ScrollOf(view);

        scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
        Settle();
        var shown = Descriptions(view);

        Assert.DoesNotContain("Row 00499", shown);
        Assert.DoesNotContain("Row 00000", shown);
        Assert.InRange(shown.Count, 5, 40);
        // the rows are in order, one after another
        var numbers = shown.Select(d => int.Parse(d["Row ".Length..])).ToList();
        Assert.Equal(numbers.OrderByDescending(n => n), numbers);
    });

    [Fact]
    public Task TheScrollBar_IsThere_WhenTheListIsLong_AndNotSideways() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, _) = await ShowAsync(db, 500);
        var scroll = ScrollOf(view);

        Assert.True(scroll.Extent.Height > scroll.Viewport.Height * 3);
        Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
    });

    // ── The rows look and behave as before ──────────────────────────────────────────────

    [Fact]
    public Task TheVisibleRows_KeepTheirMenu_TheirBackgroundAndTheirTexts() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm) = await ShowAsync(db, 300);

        foreach (var row in RowControls(view).Take(5))
        {
            var model = (TransactionRowViewModel)row.DataContext!;
            Assert.NotNull(row.ContextMenu);
            Assert.Equal(["Edit transaction", "Delete transaction"], row.ContextMenu!.Items.OfType<MenuItem>().Select(i => (string?)i.Header));
            Assert.Equal(Avalonia.Media.Color.Parse(model.RowBackground), ((Avalonia.Media.ISolidColorBrush)row.Background!).Color);
            Assert.True(row.IsEffectivelyVisible);
            Assert.Contains(row.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible);
        }
        Assert.Equal(300, vm.Transactions.Count);
    });

    [Fact]
    public Task TheRows_KeepThePaddingOfTheList() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, _) = await ShowAsync(db, 300);
        var scroll = ScrollOf(view);
        var first  = RowControls(view).First();

        var origin = first.TranslatePoint(new Point(0, 0), scroll)!.Value;

        Assert.Equal(16, origin.X, 0.5);                  // the padding of the list on the left
        Assert.Equal(8 + 2, origin.Y, 0.5);               // the padding on top and the margin of the row
        Assert.Equal(scroll.Viewport.Width - 16 - 16, first.Bounds.Width, 1.0);   // and on both sides
    });

    [Fact]
    public Task TheList_IsHidden_ForAnAccountWithoutTransactions_AndShown_WithOne() => UiTest.Run(async () =>
    {
        using var empty = new TestDatabase();
        var (emptyView, emptyVm) = await ShowAsync(empty, 0);
        var emptyList = emptyView.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "TransactionList");

        Assert.True(emptyVm.IsEmpty);
        Assert.False(emptyList.IsEffectivelyVisible);

        using var one = new TestDatabase();
        var (oneView, _) = await ShowAsync(one, 1);
        var oneList = oneView.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "TransactionList");

        Assert.True(oneList.IsEffectivelyVisible);
        Assert.Single(RowControls(oneView));
    });

    [Fact]
    public Task AShortList_StillShowsEveryRow() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm) = await ShowAsync(db, 6);

        Assert.Equal(6, RowControls(view).Count);
        Assert.Equal(6, vm.Transactions.Count);
    });
}
