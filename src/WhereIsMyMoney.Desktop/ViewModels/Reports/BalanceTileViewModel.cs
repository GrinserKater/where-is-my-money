using System.Globalization;
using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>A card of the report "Drain vs Gain": one currency with what was spent, what was received and the difference, as the user reads them.</summary>
public sealed class BalanceTileViewModel(BalanceFacet facet)
{
    private const string Minus = "−";   // the minus sign, not a hyphen

    public string CurrencyCode => facet.CurrencyCode;

    /// <summary>What was spent, not rounded: the length of the bar of the chart.</summary>
    public double SpentAmount => (double)facet.Spent;

    /// <summary>What was received, not rounded: the length of the bar of the chart.</summary>
    public double ReceivedAmount => (double)facet.Received;

    public string SpentDisplay => Money(facet.Spent);

    public string ReceivedDisplay => Money(facet.Received);

    /// <summary>The money received less the money spent, with a "+" or a "−" (no sign when they are equal).</summary>
    public string DifferenceDisplay => facet.Difference switch
    {
        > 0 => "+" + Money(facet.Difference),
        < 0 => Minus + Money(-facet.Difference),
        _   => Money(0m),
    };

    public bool IsDifferencePositive => facet.Difference > 0;

    public bool IsDifferenceNegative => facet.Difference < 0;

    /// <summary>The length of the bar of what was spent, from 0 to 1: the larger of the two amounts fills the bar.</summary>
    public double SpentShare => ShareOf(facet.Spent);

    /// <summary>The length of the bar of what was received, from 0 to 1, on the same scale as <see cref="SpentShare"/>.</summary>
    public double ReceivedShare => ShareOf(facet.Received);

    private double ShareOf(decimal amount)
    {
        var largest = Math.Max(facet.Spent, facet.Received);
        return largest <= 0 ? 0 : (double)(amount / largest);
    }

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);
}
