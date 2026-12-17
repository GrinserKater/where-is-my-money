using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels.Reports;
using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The tiles of a report lie side by side and follow the width of the window (#93).</summary>
public class ReportTilesLayoutTests
{
    private const double RoomLeftByTheMargins = 56;   // 28 px on each side

    private sealed record Shown(Window Window, DrainByPlaceView View)
    {
        public List<Border> Tiles =>
            View.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("currencyTile")).ToList();

        /// <summary>Where the tile lies in the view (its own bounds are relative to its parent).</summary>
        public Point Origin(Border tile) => tile.TranslatePoint(new Point(0, 0), View)!.Value;

        public void Settle()
        {
            for (var i = 0; i < 3; i++)
            {
                Dispatcher.UIThread.RunJobs();
                Window.UpdateLayout();
            }
        }
    }

    private static async Task<Shown> ShowAsync(double windowWidth)
    {
        var agent  = new FakeReportAgent { Spending = [ReportsViewModelTests.Eur(), ReportsViewModelTests.Chf()] };
        var vm     = new DrainByPlaceViewModel(agent);
        var view   = new DrainByPlaceView { DataContext = vm };
        var window = new Window { Content = view, Width = windowWidth, Height = 700 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await vm.LoadAsync();
        var shown = new Shown(window, view);
        shown.Settle();
        return shown;
    }

    [Fact]
    public Task InAWideWindow_TheTilesLieSideBySide_AndFillTheRow() => UiTest.Run(async () =>
    {
        var s     = await ShowAsync(900);
        var tiles = s.Tiles;

        Assert.Equal(2, tiles.Count);
        Assert.Equal(s.Origin(tiles[0]).Y, s.Origin(tiles[1]).Y);
        Assert.True(s.Origin(tiles[1]).X > s.Origin(tiles[0]).X);
        var room = 900 - RoomLeftByTheMargins;
        Assert.Equal(TileLayout.WidthFor(room), tiles[0].Bounds.Width, 3);
        Assert.Equal(room, tiles[0].Bounds.Width + TileLayout.Spacing + tiles[1].Bounds.Width, 3);
        Assert.Equal(TileLayout.Spacing, s.Origin(tiles[1]).X - s.Origin(tiles[0]).X - tiles[0].Bounds.Width, 3);
    });

    [Fact]
    public Task InANarrowWindow_TheTilesLieOneUnderTheOther() => UiTest.Run(async () =>
    {
        var s     = await ShowAsync(500);
        var tiles = s.Tiles;

        Assert.Equal(2, tiles.Count);
        Assert.True(s.Origin(tiles[1]).Y > s.Origin(tiles[0]).Y);
        Assert.Equal(s.Origin(tiles[0]).X, s.Origin(tiles[1]).X);
        Assert.Equal(500 - RoomLeftByTheMargins, tiles[0].Bounds.Width, 3);
        Assert.Equal(TileLayout.Spacing, s.Origin(tiles[1]).Y - s.Origin(tiles[0]).Y - tiles[0].Bounds.Height, 3);
    });

    [Fact]
    public Task WhenTheTilesWouldBeWiderThanTheLimit_TheyStopAtIt() => UiTest.Run(async () =>
    {
        var s     = await ShowAsync(1100);   // room for two tiles of more than the limit each
        var tiles = s.Tiles;

        Assert.All(tiles, t => Assert.Equal(TileLayout.MaxWidth, t.Bounds.Width, 3));
        Assert.Equal(s.Origin(tiles[0]).Y, s.Origin(tiles[1]).Y);
    });

    [Fact]
    public Task InAVeryWideWindow_MoreTilesFitInARow_NoneWiderThanTheLimit() => UiTest.Run(async () =>
    {
        var s     = await ShowAsync(2400);
        var tiles = s.Tiles;

        Assert.Equal(s.Origin(tiles[0]).Y, s.Origin(tiles[1]).Y);
        var expected = TileLayout.WidthFor(2400 - RoomLeftByTheMargins);   // the layout rounds to whole pixels
        Assert.All(tiles, t => Assert.InRange(t.Bounds.Width, expected - 1, expected + 1));
        Assert.All(tiles, t => Assert.InRange(t.Bounds.Width, TileLayout.MinWidth, TileLayout.MaxWidth));
    });

    [Fact]
    public Task WhenTheWindowIsResized_TheTilesFollow() => UiTest.Run(async () =>
    {
        var s     = await ShowAsync(900);
        var tiles = s.Tiles;
        Assert.Equal(s.Origin(tiles[0]).Y, s.Origin(tiles[1]).Y);

        s.Window.Width = 500;
        s.Settle();

        Assert.True(s.Origin(tiles[1]).Y > s.Origin(tiles[0]).Y);
        Assert.Equal(500 - RoomLeftByTheMargins, tiles[0].Bounds.Width, 3);
    });
}
