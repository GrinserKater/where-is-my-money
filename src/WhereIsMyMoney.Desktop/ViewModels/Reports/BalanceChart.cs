using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>
/// The chart of a card of the report "Drain vs Gain": two bars on one scale, the drain (red) above the gain (green), each with its amount at
/// the end. It holds what the chart control draws; the amounts are the ones of the card.
/// </summary>
public sealed class BalanceChart
{
    /// <summary>
    /// The length of the bar of a side with nothing. The library draws nothing for a value of exactly zero, not even the label, and the card
    /// says "0.00" there: the shortest bar that it draws (too short to be seen) keeps the label.
    /// </summary>
    public const double EmptyBar = 0.0001;

    /// <summary>The scale when both sides have nothing: the library would stretch the two tiny bars over the whole width.</summary>
    public const double EmptyScale = 1;

    private readonly string[] _labels;

    /// <param name="spent">What was spent: the length of the bar of the drain.</param>
    /// <param name="received">What was received: the length of the bar of the gain.</param>
    /// <param name="spentLabel">What the chart says at the end of the bar of the drain.</param>
    /// <param name="receivedLabel">What the chart says at the end of the bar of the gain.</param>
    public BalanceChart(double spent, double received, string spentLabel, string receivedLabel)
    {
        _labels = [spentLabel, receivedLabel];
        Height  = 2 * TileChart.RowHeight;

        var names = new SolidColorPaint(SKColor.Parse(TileChart.LightColor)) { SKTypeface = ChartFonts.NewRegular() };

        // a series has the value of one row only: the two bars are in the same place of their rows, and a side with nothing has a bar of zero
        Series =
        [
            Bar([Length(spent), null], TileChart.DrainColor),
            Bar([null, Length(received)], TileChart.GainColor),
        ];

        YAxes =
        [
            new Axis
            {
                Labels          = ["Drain", "Gain"],
                IsInverted      = true,
                LabelsPaint     = names,
                TextSize        = 13,
                MinStep         = 1,
                ForceStepToMin  = true,
                SeparatorsPaint = null,
            },
        ];

        var longest = Math.Max(spent, received);
        XAxes =
        [
            new Axis
            {
                IsVisible = false,
                MinLimit  = 0,
                MaxLimit  = longest > 0 ? longest * TileChart.RoomForLabel : EmptyScale,
            },
        ];
    }

    public ISeries[] Series { get; }

    public Axis[] XAxes { get; }

    public Axis[] YAxes { get; }

    /// <summary>What the chart says at the end of the bars: the drain, then the gain.</summary>
    public IReadOnlyList<string> Labels => _labels;

    /// <summary>The height of the chart: two rows.</summary>
    public double Height { get; }

    /// <summary>The bars fill the whole height; only the left side is left to the library, for the names.</summary>
    public Margin DrawMargin { get; } = new(Margin.Auto, 0, 0, 0);

    /// <summary>The label of the bar at <paramref name="index"/> (0 the drain, 1 the gain); nothing when there is no such bar.</summary>
    public string LabelAt(int index) => index >= 0 && index < _labels.Length ? _labels[index] : string.Empty;

    private static double Length(double amount) => amount > 0 ? amount : EmptyBar;

    private RowSeries<double?> Bar(double?[] values, string color) => new()
    {
        Values              = values,
        IgnoresBarPosition  = true,
        Fill                = new SolidColorPaint(SKColor.Parse(color)),
        DataLabelsPaint     = new SolidColorPaint(SKColor.Parse(TileChart.LightColor)) { SKTypeface = ChartFonts.NewMedium() },
        DataLabelsSize      = 13,
        DataLabelsPosition  = DataLabelsPosition.End,
        DataLabelsFormatter = point => LabelAt(point.Index),
        MaxBarWidth         = 18,
        Rx                  = 4,
        Ry                  = 4,
    };
}
