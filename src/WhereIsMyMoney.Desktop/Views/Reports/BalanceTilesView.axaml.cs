using Avalonia;
using Avalonia.Controls;

namespace WhereIsMyMoney.Desktop.Views.Reports;

/// <summary>The cards of the report "Drain vs Gain", side by side as far as the window is wide (see <see cref="TileLayout"/>).</summary>
public partial class BalanceTilesView : UserControl
{
    public static readonly StyledProperty<double> TileWidthProperty =
        AvaloniaProperty.Register<BalanceTilesView, double>(nameof(TileWidth), TileLayout.MinWidth);

    /// <summary>The width of every card; it follows the width of the window (see <see cref="TileLayout"/>).</summary>
    public double TileWidth
    {
        get => GetValue(TileWidthProperty);
        private set => SetValue(TileWidthProperty, value);
    }

    public BalanceTilesView()
    {
        InitializeComponent();
        TilesPanel.SizeChanged += (_, e) => TileWidth = TileLayout.WidthFor(e.NewSize.Width);
    }
}
