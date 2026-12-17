namespace WhereIsMyMoney.Core.Reports;

/// <summary>A report cut by one currency (of the accounts): its total and its rows, largest first. Currencies are never converted into each other.</summary>
public record CurrencyFacet
{
    public string CurrencyCode { get; init; } = string.Empty;
    public decimal Total       { get; init; }
    public IReadOnlyList<FacetRow> Rows { get; init; } = [];
}
