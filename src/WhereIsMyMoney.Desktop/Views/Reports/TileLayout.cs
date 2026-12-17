namespace WhereIsMyMoney.Desktop.Views.Reports;

/// <summary>How wide a tile of a report is: as many tiles as fit in a row at the minimum width, sharing the room, none wider than the limit.</summary>
public static class TileLayout
{
    public const double MinWidth = 360;
    public const double MaxWidth = 480;

    /// <summary>The gap between two tiles, in a row and between the rows.</summary>
    public const double Spacing = 16;

    /// <summary>The width of a tile when <paramref name="room"/> is what the window leaves for the tiles.</summary>
    public static double WidthFor(double room)
    {
        // Before the first layout nothing is known: the minimum width does no harm.
        if (!double.IsFinite(room) || room <= 0)
            return MinWidth;

        var columns = Math.Max(1, (int)Math.Floor((room + Spacing) / (MinWidth + Spacing)));
        var width   = (room - Spacing * (columns - 1)) / columns;
        return Math.Min(width, MaxWidth);
    }
}
