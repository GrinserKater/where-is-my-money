using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The look of a row of the sidebar (#62): the open account has a border in the accent colour and a light fill of it, the highlight of
/// a row (the open account, the pointer over it) covers the whole row, the drag handle included, with rounded corners on every side,
/// and the colour of the account is kept.
/// </summary>
public class AccountRowHighlightViewTests
{
    private static readonly Color Accent = Color.Parse("#7C6AF7");

    private sealed record Rows(Guid Active, Guid Coloured, Guid Hidden, Guid Archived);

    private static async Task<(MainViewModel Vm, AccountsView View, Window Window, Rows Ids, TestDatabase Db)> ShowAsync()
    {
        var db = new TestDatabase();
        var coloured = Guid.CreateVersion7();
        var hidden   = Guid.CreateVersion7();
        var archived = Guid.CreateVersion7();
        db.Context.AddRange(
            new AccountEntity { Id = coloured, Name = "Coloured", CurrencyCode = "EUR", SortOrder = 2, Color = "#2E7D32" },
            new AccountEntity { Id = hidden,   Name = "Hidden",   CurrencyCode = "EUR", SortOrder = 3, IsHidden = true, Color = "#1565C0" },
            new AccountEntity { Id = archived, Name = "Old",      CurrencyCode = "EUR", SortOrder = 4, IsArchived = true });
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();

        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        vm.IsHiddenSectionExpanded   = true;
        vm.IsArchivedSectionExpanded = true;

        var view   = new AccountsView { DataContext = vm };
        var window = new Window { Content = view, Width = 260, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (vm, view, window, new Rows(db.AccountId, coloured, hidden, archived), db);
    }

    private static List<Panel> RowPanels(Control view) =>
        view.GetVisualDescendants().OfType<Panel>().Where(p => p.Classes.Contains("accountRow")).ToList();

    private static Panel PanelOf(Control view, Guid id) =>
        RowPanels(view).Single(p => p.DataContext is AccountRowViewModel row && row.Id == id);

    private static Border Layer(Panel row, string name) =>
        row.Children.OfType<Border>().Single(b => b.Classes.Contains(name));

    private static Color ColorOf(IBrush? brush) => (brush as ISolidColorBrush)?.Color ?? Colors.Transparent;

    private static Point CenterOf(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static async Task OpenAsync(MainViewModel vm, Guid id)
    {
        var row = vm.Groups.SelectMany(g => g.Accounts).Concat(vm.HiddenAccounts).Concat(vm.ArchivedAccounts).Single(r => r.Id == id);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Hover(Window window, Point point)
    {
        window.MouseMove(point);
        Dispatcher.UIThread.RunJobs();
    }

    // ── The open account ────────────────────────────────────────────────────────────────

    [Fact]
    public Task EveryAccountOfEveryKind_HasARowWithItsLayers() => UiTest.Run(async () =>
    {
        var (_, view, _, _, db) = await ShowAsync();
        using var _db = db;

        var rows = RowPanels(view);

        Assert.Equal(5, rows.Count);   // two of the database, the coloured, the hidden and the archived one
        foreach (var row in rows)
            Layer(row, "rowState");
        foreach (var row in rows.Where(r => ((AccountRowViewModel)r.DataContext!).IsArchived))
            Assert.DoesNotContain(row.Children.OfType<Border>(), b => b.Classes.Contains("rowTint"));   // an archived row has no colour
        foreach (var row in rows.Where(r => !((AccountRowViewModel)r.DataContext!).IsArchived))
            Layer(row, "rowTint");
    });

    [Fact]
    public Task TheRowOfTheOpenAccount_HasAnAccentBorderAndAFill_InEveryKindOfList() => UiTest.Run(async () =>
    {
        var (vm, view, _, ids, db) = await ShowAsync();
        using var _db = db;

        foreach (var id in new[] { ids.Active, ids.Coloured, ids.Hidden, ids.Archived })
        {
            await OpenAsync(vm, id);

            var selected = PanelOf(view, id);
            Assert.Contains("selected", selected.Classes);
            var state = Layer(selected, "rowState");
            Assert.Equal(Accent, ColorOf(state.BorderBrush));
            Assert.Equal(Color.Parse("#247C6AF7"), ColorOf(state.Background));

            foreach (var other in RowPanels(view).Where(p => p != selected))
            {
                Assert.DoesNotContain("selected", other.Classes);
                var otherState = Layer(other, "rowState");
                Assert.Equal(Colors.Transparent, ColorOf(otherState.BorderBrush));
                Assert.Equal(Colors.Transparent, ColorOf(otherState.Background));
            }
        }
    });

    [Fact]
    public Task WhenNoAccountIsOpen_NoRowIsHighlighted() => UiTest.Run(async () =>
    {
        var (_, view, _, _, db) = await ShowAsync();
        using var _db = db;

        Assert.Equal(5, RowPanels(view).Count);
        Assert.All(RowPanels(view), p =>
        {
            Assert.DoesNotContain("selected", p.Classes);
            Assert.Equal(Colors.Transparent, ColorOf(Layer(p, "rowState").BorderBrush));
        });
    });

    [Fact]
    public Task TheBorder_IsThereAlways_SoARowDoesNotMoveWhenItIsOpened() => UiTest.Run(async () =>
    {
        var (vm, view, _, ids, db) = await ShowAsync();
        using var _db = db;
        foreach (var id in new[] { ids.Active, ids.Coloured, ids.Hidden, ids.Archived })
        {
            var panel  = PanelOf(view, id);
            var before = panel.Bounds;
            Assert.Equal(new Thickness(1), Layer(panel, "rowState").BorderThickness);

            await OpenAsync(vm, id);

            Assert.Equal(before, panel.Bounds);
            Assert.Equal(new Thickness(1), Layer(panel, "rowState").BorderThickness);
        }
    });

    // ── The whole row ───────────────────────────────────────────────────────────────────

    [Fact]
    public Task TheStateLayer_CoversTheWholeRow_WithRoundedCorners_HandleIncluded() => UiTest.Run(async () =>
    {
        var (_, view, _, ids, db) = await ShowAsync();
        using var _db = db;

        foreach (var id in new[] { ids.Active, ids.Coloured, ids.Hidden, ids.Archived })
        {
            var panel = PanelOf(view, id);
            var state = Layer(panel, "rowState");

            Assert.Equal(new Rect(panel.Bounds.Size), state.Bounds);
            Assert.Equal(new CornerRadius(8), state.CornerRadius);
            if (id != ids.Archived)
                Assert.Equal(new CornerRadius(8), Layer(panel, "rowTint").CornerRadius);
            Assert.False(state.IsHitTestVisible);

            foreach (var part in panel.GetVisualDescendants().OfType<Control>().Where(c => c.Name == "DragHandleArea" || c is Button))
            {
                var topLeft = part.TranslatePoint(new Point(0, 0), panel)!.Value;
                Assert.True(new Rect(panel.Bounds.Size).Contains(new Rect(topLeft, part.Bounds.Size)), $"{part.Name ?? part.GetType().Name} of {id}");
            }
        }
    });

    [Fact]
    public Task TheDragHandle_IsInsideTheRow_OfEveryRowOfAGroup_AndKeepsItsName() => UiTest.Run(async () =>
    {
        var (_, view, _, ids, db) = await ShowAsync();
        using var _db = db;

        foreach (var id in new[] { ids.Active, ids.Coloured })
        {
            var handle = PanelOf(view, id).GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DragHandleArea");
            Assert.Equal(Colors.Transparent, ColorOf(handle.Background));   // the colour of the account is in the tint layer
        }
        Assert.DoesNotContain(PanelOf(view, ids.Hidden).GetVisualDescendants().OfType<Border>(), b => b.Name == "DragHandleArea");
    });

    [Fact]
    public Task ThePointerOverARow_LightensTheWholeRow_FromTheHandleToTheEnd() => UiTest.Run(async () =>
    {
        var (_, view, window, ids, db) = await ShowAsync();
        using var _db = db;
        var panel  = PanelOf(view, ids.Active);
        var state  = Layer(panel, "rowState");
        var handle = panel.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "DragHandleArea");
        var button = panel.GetVisualDescendants().OfType<Button>().Single(b => b.ContextMenu is not null);

        Hover(window, CenterOf(handle, window));
        Assert.Equal(Color.Parse("#14FFFFFF"), ColorOf(state.Background));

        Hover(window, CenterOf(button, window));
        Assert.Equal(Color.Parse("#14FFFFFF"), ColorOf(state.Background));

        Hover(window, new Point(window.Width - 2, window.Height - 2));
        Assert.Equal(Colors.Transparent, ColorOf(state.Background));
    });

    [Fact]
    public Task ThePointerOverARow_LightensOnlyThatRow_InEveryKindOfList() => UiTest.Run(async () =>
    {
        var (_, view, window, ids, db) = await ShowAsync();
        using var _db = db;

        foreach (var id in new[] { ids.Active, ids.Coloured, ids.Hidden, ids.Archived })
        {
            var panel = PanelOf(view, id);
            Hover(window, CenterOf(panel, window));

            Assert.Equal(Color.Parse("#14FFFFFF"), ColorOf(Layer(panel, "rowState").Background));
            foreach (var other in RowPanels(view).Where(p => p != panel))
                Assert.Equal(Colors.Transparent, ColorOf(Layer(other, "rowState").Background));
        }
    });

    [Fact]
    public Task TheOpenRow_UnderThePointer_IsFilledSomewhatMore() => UiTest.Run(async () =>
    {
        var (vm, view, window, ids, db) = await ShowAsync();
        using var _db = db;
        await OpenAsync(vm, ids.Active);
        var panel = PanelOf(view, ids.Active);

        Hover(window, CenterOf(panel, window));

        var state = Layer(panel, "rowState");
        Assert.Equal(Color.Parse("#2E7C6AF7"), ColorOf(state.Background));
        Assert.Equal(Accent, ColorOf(state.BorderBrush));
    });

    [Fact]
    public Task TheButtonOfARow_DoesNotPaintItsOwnHighlight() => UiTest.Run(async () =>
    {
        var (_, view, window, ids, db) = await ShowAsync();
        using var _db = db;

        foreach (var id in new[] { ids.Active, ids.Coloured, ids.Hidden, ids.Archived })
        {
            var panel  = PanelOf(view, id);
            var button = panel.GetVisualDescendants().OfType<Button>().Single(b => b.ContextMenu is not null);
            Assert.Equal(Colors.Transparent, ColorOf(button.Background));

            Hover(window, CenterOf(button, window));

            var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().Single(p => p.Name == "PART_ContentPresenter");
            Assert.Equal(Colors.Transparent, ColorOf(presenter.Background));

            // nor while it is pressed (the pointer leaves it before the release, so nothing is clicked)
            var inside = CenterOf(button, window);
            window.MouseDown(inside, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(button.Classes.Contains(":pressed"), "the button is pressed");
            Assert.Equal(Colors.Transparent, ColorOf(presenter.Background));
            window.MouseMove(new Point(window.Width - 2, window.Height - 2));
            window.MouseUp(new Point(window.Width - 2, window.Height - 2), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
        }
    });

    // ── The colour of the account ───────────────────────────────────────────────────────

    [Fact]
    public Task TheColourOfAnAccount_IsKept_InTheTintLayer() => UiTest.Run(async () =>
    {
        var (vm, view, _, ids, db) = await ShowAsync();
        using var _db = db;

        Assert.Equal(Color.Parse("#102E7D32"), ColorOf(Layer(PanelOf(view, ids.Coloured), "rowTint").Background));
        Assert.Equal(Color.Parse("#101565C0"), ColorOf(Layer(PanelOf(view, ids.Hidden), "rowTint").Background));
        Assert.Equal(Colors.Transparent, ColorOf(Layer(PanelOf(view, ids.Active), "rowTint").Background));

        await OpenAsync(vm, ids.Coloured);   // and opening the account does not take it away
        await OpenAsync(vm, ids.Hidden);
        Assert.Equal(Color.Parse("#102E7D32"), ColorOf(Layer(PanelOf(view, ids.Coloured), "rowTint").Background));
        Assert.Equal(Color.Parse("#101565C0"), ColorOf(Layer(PanelOf(view, ids.Hidden), "rowTint").Background));
    });

    [Fact]
    public Task AnArchivedRow_StaysFaded_ButItsHighlightDoesNot() => UiTest.Run(async () =>
    {
        var (vm, view, _, ids, db) = await ShowAsync();
        using var _db = db;
        await OpenAsync(vm, ids.Archived);

        var panel  = PanelOf(view, ids.Archived);
        var button = panel.GetVisualDescendants().OfType<Button>().Single(b => b.ContextMenu is not null);

        Assert.Equal(0.5, button.Opacity);
        Assert.Equal(1.0, panel.Opacity);
        Assert.Equal(1.0, Layer(panel, "rowState").Opacity);
    });
}
