using WhereIsMyMoney.Desktop.Views.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>How wide a tile of a report is, given the room the window leaves for the tiles (#93).</summary>
public class TileLayoutTests
{
    [Theory]
    [InlineData(100d)]
    [InlineData(359d)]
    [InlineData(300d)]
    public void WhenTheRoomIsNarrowerThanATile_TheTileTakesAllOfIt(double room) =>
        Assert.Equal(room, TileLayout.WidthFor(room));

    [Theory]
    [InlineData(360d, 360d)]
    [InlineData(400d, 400d)]
    [InlineData(480d, 480d)]
    [InlineData(600d, 480d)]      // one column, but a tile never gets wider than the limit
    [InlineData(735d, 480d)]      // too narrow for two tiles of the minimum width
    public void InOneColumn_TheTileFillsTheRoomUpToTheLimit(double room, double expected) =>
        Assert.Equal(expected, TileLayout.WidthFor(room));

    [Theory]
    [InlineData(736d, 360d)]      // two tiles of the minimum width and the gap between them
    [InlineData(844d, 414d)]
    [InlineData(960d, 472d)]
    [InlineData(1000d, 480d)]
    [InlineData(1488d, 360d)]     // four tiles of the minimum width and three gaps
    public void InSeveralColumns_TheTilesShareTheRoom_WithAGapBetweenThem(double room, double expected) =>
        Assert.Equal(expected, TileLayout.WidthFor(room));

    [Theory]
    [InlineData(0d)]
    [InlineData(-10d)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void BeforeTheWindowIsMeasured_TheTileHasTheMinimumWidth(double room) =>
        Assert.Equal(360d, TileLayout.WidthFor(room));

    [Fact]
    public void ForAnyRoom_TheRowOfTilesFitsAndTheTileIsWithinTheLimits()
    {
        for (var room = 1d; room <= 4000d; room += 0.5d)
        {
            var width   = TileLayout.WidthFor(room);
            var columns = Math.Max(1, (int)Math.Floor((room + TileLayout.Spacing) / (TileLayout.MinWidth + TileLayout.Spacing)));

            Assert.True(width <= TileLayout.MaxWidth, $"room {room}: {width} is wider than the limit");
            Assert.True(width >= Math.Min(room, TileLayout.MinWidth), $"room {room}: {width} is narrower than it may be");
            Assert.True(columns * width + (columns - 1) * TileLayout.Spacing <= room + 1e-9, $"room {room}: the row does not fit");
        }
    }
}
