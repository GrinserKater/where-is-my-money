using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The widget at the top of the sidebar (#69): "Total by currency", a line per currency, four lines at most, then it scrolls.</summary>
public class TotalsWidgetViewTests
{
    private const double LineHeight = 24;

    private static readonly string[] Codes = ["CHF", "PLN", "USD", "GBP", "SEK", "NOK", "DKK", "CZK"];

    /// <summary>The database has two EUR accounts; this adds one account in each of the first <paramref name="more"/> other currencies.</summary>
    private static async Task<(MainViewModel Vm, AccountsView View, Window Window)> ShowAsync(TestDatabase db, int more)
    {
        for (var i = 0; i < more; i++)
        {
            db.Context.Add(new CurrencyEntity { Code = Codes[i], Name = Codes[i] });
            db.Context.Add(new AccountEntity
            {
                Id = Guid.CreateVersion7(), Name = $"Account {Codes[i]}", CurrencyCode = Codes[i],
                InitialBalance = 1000m * (i + 1), SortOrder = 10 + i,
            });
        }
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();

        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        var view   = new AccountsView { DataContext = vm };
        var window = new Window { Content = view, Width = 260, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (vm, view, window);
    }

    private static List<Grid> Lines(Control view) =>
        view.GetVisualDescendants().OfType<Grid>().Where(g => g.Classes.Contains("totalLine")).ToList();

    private static ScrollViewer Scroll(Control view) =>
        view.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "TotalsScroll");

    private static string Text(Control line, string cls) =>
        line.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains(cls)).Text!;

    // ── The title and the lines ─────────────────────────────────────────────────────────

    [Fact]
    public Task TheTitle_IsTotalByCurrency_NotNetWealth() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, view, _) = await ShowAsync(db, more: 2);

        var texts = view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

        Assert.Contains("TOTAL BY CURRENCY", texts);
        Assert.DoesNotContain("NET WEALTH", texts);
    });

    [Fact]
    public Task EveryCurrency_HasALine_WithItsCodeAndItsSum_LargestFirst() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, view, _) = await ShowAsync(db, more: 2);   // EUR 0, CHF 1000, PLN 2000

        var lines = Lines(view);

        Assert.Equal(["PLN", "CHF", "EUR"], lines.Select(l => Text(l, "totalCurrency")));
        Assert.Equal([2000m.ToString("N2"), 1000m.ToString("N2"), 0m.ToString("N2")], lines.Select(l => Text(l, "totalAmount")));
    });

    [Fact]
    public Task ALine_ShowsTheCodeOnTheLeft_AndTheSumOnTheRight() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, view, _) = await ShowAsync(db, more: 1);
        var line   = Lines(view).First();
        var code   = line.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("totalCurrency"));
        var amount = line.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("totalAmount"));

        // where the text is drawn: the box of a text block that is stretched wider than its text keeps the text at its left
        var codeLeft    = code.TranslatePoint(new Point(0, 0), line)!.Value.X;
        var amountRight = amount.TranslatePoint(new Point(amount.DesiredSize.Width, 0), line)!.Value.X;

        Assert.True(codeLeft < 5, $"the code starts at the left edge ({codeLeft})");
        Assert.True(Math.Abs(line.Bounds.Width - amountRight) < 1, $"the sum ends at the right edge ({amountRight} of {line.Bounds.Width})");
        Assert.Equal(LineHeight, line.Bounds.Height);
    });

    // ── Four lines, then scrolling ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    public Task UpToFourCurrencies_AreAllShown_WithoutScrolling(int more, int lines) => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, view, _) = await ShowAsync(db, more);
        var scroll = Scroll(view);

        Assert.Equal(lines, Lines(view).Count);
        Assert.Equal(lines * LineHeight, scroll.Bounds.Height);
        Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5);
    });

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    public Task MoreThanFourCurrencies_ShowFourLines_AndScroll(int more) => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, view, _) = await ShowAsync(db, more);
        var scroll = Scroll(view);

        Assert.Equal(4 * LineHeight, scroll.Bounds.Height);
        Assert.Equal((more + 1) * LineHeight, scroll.Extent.Height);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);

        scroll.Offset = new Vector(0, LineHeight);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(LineHeight, scroll.Offset.Y);
    });

    [Fact]
    public Task TheWidget_DoesNotGrowBeyondFourLines() => UiTest.Run(async () =>
    {
        using var db4 = new TestDatabase();
        var (_, view4, _) = await ShowAsync(db4, more: 3);   // four currencies
        var widget4 = view4.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "TotalsWidget");
        using var db8 = new TestDatabase();
        var (_, view8, _) = await ShowAsync(db8, more: 7);   // eight currencies
        var widget8 = view8.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "TotalsWidget");

        Assert.Equal(widget4.Bounds.Height, widget8.Bounds.Height);
    });

    [Fact]
    public Task AScrollbar_IsOnlyThereWhenItIsNeeded_AndNeverSideways() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, view, _) = await ShowAsync(db, more: 6);
        var scroll = Scroll(view);

        Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
        Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
    });

    // ── The eye ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheEye_HidesAndShowsTheLines() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (vm, view, _) = await ShowAsync(db, more: 2);
        Assert.All(Lines(view), l => Assert.True(l.IsEffectivelyVisible));

        vm.ToggleTotalsVisibilityCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.AreTotalsVisible);
        Assert.All(Lines(view), l => Assert.False(l.IsEffectivelyVisible));
        Assert.Contains("TOTAL BY CURRENCY", view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

        vm.ToggleTotalsVisibilityCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.AreTotalsVisible);
        Assert.All(Lines(view), l => Assert.True(l.IsEffectivelyVisible));
    });

    [Fact]
    public Task TheButtonOfTheEye_IsStillInTheWidget_WithItsTip() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (_, view, _) = await ShowAsync(db, more: 1);

        var widget = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "TotalsWidget");
        var button = widget.GetVisualDescendants().OfType<Button>().Single();

        Assert.Equal("Show/hide totals", ToolTip.GetTip(button));
    });

    // ── Whole row of the widget ─────────────────────────────────────────────────────────

    [Fact]
    public Task WithoutAnyAccount_TheWidgetShowsOnlyItsTitle() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        db.Context.RemoveRange(db.Context.Accounts);
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        var view   = new AccountsView { DataContext = vm };
        new Window { Content = view, Width = 260, Height = 900 }.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(Lines(view));
        Assert.Contains("TOTAL BY CURRENCY", view.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
    });
}
