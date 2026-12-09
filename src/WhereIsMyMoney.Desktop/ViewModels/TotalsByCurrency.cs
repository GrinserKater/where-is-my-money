namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>The sum of the balances of the accounts in one currency (a line of the widget "Total by currency").</summary>
public sealed record CurrencyTotalViewModel(string CurrencyCode, decimal Amount)
{
    public string AmountDisplay => $"{Amount:N2}";
}

/// <summary>Adds up the balances of the accounts per currency: the app has no exchange rates, so currencies are never mixed.</summary>
public static class TotalsByCurrency
{
    /// <summary>
    /// One total per currency of the accounts that are not archived (the hidden ones are counted), the one with the largest
    /// absolute value first; equal values by the code of the currency. A currency of such an account has a total also when it is 0.
    /// </summary>
    public static IReadOnlyList<CurrencyTotalViewModel> Compute(IEnumerable<AccountRowViewModel> rows) => rows
        .Where(r => !r.IsArchived)
        .GroupBy(r => r.CurrencyCode.ToUpperInvariant())
        .Select(g => new CurrencyTotalViewModel(g.Key, g.Sum(r => r.Balance)))
        .OrderByDescending(t => Math.Abs(t.Amount))
        .ThenBy(t => t.CurrencyCode, StringComparer.Ordinal)
        .ToList();
}
