using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>
/// The chart of a card of a report: a bar for every row, the largest on top, with the name on the axis and the amount and the percent
/// at the end of the bar. It holds what the chart control draws; the figures are the ones of the list.
/// </summary>
public sealed class TileChart
{
    /// <summary>The colour of the bars of the spending.</summary>
    public const string DrainColor = "#E8808F";

    /// <summary>The colour of the bars of the income.</summary>
    public const string GainColor = "#6FCF97";

    /// <summary>The height that a bar and its gap take.</summary>
    public const double RowHeight = 34;

    /// <summary>A longer name is cut to this many characters (the last one is a dots), so that it does not take the room of the bars.</summary>
    public const int MaxNameLength = 18;

    /// <summary>The scale is this many times the longest bar, which leaves the room for the label after it.</summary>
    public const double RoomForLabel = 2.1;

    /// <summary>The colour of the texts of the charts.</summary>
    public const string LightColor = "#F0F0F5";

    private readonly string[] _labels;

    public TileChart(IReadOnlyList<ReportTileRowViewModel> rows, string barColor)
    {
        _labels = rows.Select(r => r.ChartLabel).ToArray();
        Height  = rows.Count * RowHeight;

        var names  = new SolidColorPaint(SKColor.Parse(LightColor)) { SKTypeface = ChartFonts.NewRegular() };
        var labels = new SolidColorPaint(SKColor.Parse(LightColor)) { SKTypeface = ChartFonts.NewMedium() };
        Series =
        [
            new RowSeries<double>
            {
                Values              = rows.Select(r => r.Amount).ToArray(),
                Fill                = new SolidColorPaint(SKColor.Parse(barColor)),
                DataLabelsPaint     = labels,
                DataLabelsSize      = 13,
                DataLabelsPosition  = DataLabelsPosition.End,
                DataLabelsFormatter = point => LabelAt(point.Index),
                MaxBarWidth         = 18,
                Padding             = 6,
                Rx                  = 4,
                Ry                  = 4,
            },
        ];

        YAxes =
        [
            new Axis
            {
                Labels         = rows.Select(r => Shorten(r.Name)).ToArray(),
                IsInverted     = true,
                LabelsPaint    = names,
                TextSize       = 13,
                MinStep        = 1,
                ForceStepToMin = true,
                SeparatorsPaint = null,
            },
        ];

        XAxes =
        [
            new Axis
            {
                IsVisible = false,
                MinLimit  = 0,
                MaxLimit  = rows.Count == 0 ? null : rows.Max(r => r.Amount) * RoomForLabel,
            },
        ];
    }

    public ISeries[] Series { get; }

    public Axis[] XAxes { get; }

    public Axis[] YAxes { get; }

    /// <summary>What the chart says at the end of every bar, in the order of the bars.</summary>
    public IReadOnlyList<string> Labels => _labels;

    /// <summary>The height of the chart: it grows with the number of the bars.</summary>
    public double Height { get; }

    /// <summary>
    /// The bars fill the whole height; only the left side is left to the library, for the names. With the margins of the library a single bar
    /// is a thin line.
    /// </summary>
    public Margin DrawMargin { get; } = new(Margin.Auto, 0, 0, 0);

    /// <summary>The label of the bar at <paramref name="index"/>; nothing when there is no such bar.</summary>
    public string LabelAt(int index) => index >= 0 && index < _labels.Length ? _labels[index] : string.Empty;

    private static string Shorten(string name) => name.Length <= MaxNameLength ? name : name[..(MaxNameLength - 1)] + "…";
}
