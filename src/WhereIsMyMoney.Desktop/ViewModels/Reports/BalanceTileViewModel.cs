using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>A card of the report "Drain vs Gain": one currency with what was spent, what was received and the difference, as the user reads them.</summary>
public sealed partial class BalanceTileViewModel : ObservableObject, IDisposable
{
    private const string Minus = "−";   // the minus sign, not a hyphen

    private readonly BalanceFacet _facet;

    public BalanceTileViewModel(BalanceFacet facet, ReportDisplay display)
    {
        _facet  = facet;
        Display = display;
        Chart   = display.IsChart ? NewChart() : null;
        display.PropertyChanged += OnDisplayChanged;
    }

    public string CurrencyCode => _facet.CurrencyCode;

    /// <summary>Whether the card shows its bars as a list or as a chart: the choice of the reports.</summary>
    public ReportDisplay Display { get; }

    /// <summary>
    /// The two bars as a chart, while the chart is chosen (otherwise null). Every time the chart is chosen it is a new one, so that the chart
    /// control is drawn anew and plays its animation again, and a chart that was shown is never drawn again (the library releases what it
    /// drew with when a chart is closed).
    /// </summary>
    [ObservableProperty]
    public partial BalanceChart? Chart { get; private set; }

    private BalanceChart NewChart() => new(SpentAmount, ReceivedAmount, SpentDisplay, ReceivedDisplay);

    private void OnDisplayChanged(object? sender, PropertyChangedEventArgs e)
    {
        // one switch tells the card twice (the chart and the list): the card changes once
        if (Display.IsChart == (Chart is not null))
            return;

        Chart = Display.IsChart ? NewChart() : null;
    }

    /// <summary>The card is replaced or its report is closed: it no longer follows the choice of the reports.</summary>
    public void Dispose()
    {
        Display.PropertyChanged -= OnDisplayChanged;
        Chart = null;
    }

    /// <summary>What was spent, not rounded: the length of the bar of the chart.</summary>
    public double SpentAmount => (double)_facet.Spent;

    /// <summary>What was received, not rounded: the length of the bar of the chart.</summary>
    public double ReceivedAmount => (double)_facet.Received;

    public string SpentDisplay => Money(_facet.Spent);

    public string ReceivedDisplay => Money(_facet.Received);

    /// <summary>The money received less the money spent, with a "+" or a "−" (no sign when they are equal).</summary>
    public string DifferenceDisplay => _facet.Difference switch
    {
        > 0 => "+" + Money(_facet.Difference),
        < 0 => Minus + Money(-_facet.Difference),
        _   => Money(0m),
    };

    public bool IsDifferencePositive => _facet.Difference > 0;

    public bool IsDifferenceNegative => _facet.Difference < 0;

    /// <summary>The length of the bar of what was spent, from 0 to 1: the larger of the two amounts fills the bar.</summary>
    public double SpentShare => ShareOf(_facet.Spent);

    /// <summary>The length of the bar of what was received, from 0 to 1, on the same scale as <see cref="SpentShare"/>.</summary>
    public double ReceivedShare => ShareOf(_facet.Received);

    private double ShareOf(decimal amount)
    {
        var largest = Math.Max(_facet.Spent, _facet.Received);
        return largest <= 0 ? 0 : (double)(amount / largest);
    }

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);
}
