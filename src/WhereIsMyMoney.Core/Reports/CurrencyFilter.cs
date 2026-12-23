namespace WhereIsMyMoney.Core.Reports;

/// <summary>
/// The currencies that a report counts, by the code of the currency of the account (such as "EUR"); no currency chosen means all of them.
/// The currencies are the same whatever their order. The codes are compared as they are.
/// </summary>
public sealed record CurrencyFilter
{
    public CurrencyFilter(IEnumerable<string> codes)
    {
        Codes = codes.ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>No currency is chosen: every currency counts.</summary>
    public static CurrencyFilter None { get; } = new([]);

    /// <summary>The codes of the chosen currencies.</summary>
    public IReadOnlySet<string> Codes { get; }

    public bool IsEmpty => Codes.Count == 0;

    public bool Equals(CurrencyFilter? other) => other is not null && Codes.SetEquals(other.Codes);

    public override int GetHashCode() => Codes.Aggregate(0, (hash, code) => hash ^ StringComparer.Ordinal.GetHashCode(code));
}
