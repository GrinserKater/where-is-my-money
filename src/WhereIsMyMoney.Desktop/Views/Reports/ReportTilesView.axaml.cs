using Avalonia;
using Avalonia.Controls;

namespace WhereIsMyMoney.Desktop.Views.Reports;

public partial class ReportTilesView : UserControl
{
    public static readonly StyledProperty<double> TileWidthProperty =
        AvaloniaProperty.Register<ReportTilesView, double>(nameof(TileWidth), TileLayout.MinWidth);

    /// <summary>The width of every tile; it follows the width of the window (see <see cref="TileLayout"/>).</summary>
    public double TileWidth
    {
        get => GetValue(TileWidthProperty);
        private set => SetValue(TileWidthProperty, value);
    }

    public ReportTilesView()
    {
        InitializeComponent();
        TilesPanel.SizeChanged += (_, e) => TileWidth = TileLayout.WidthFor(e.NewSize.Width);
    }
}
