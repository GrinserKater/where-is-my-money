namespace WhereIsMyMoney.Core.Models;

/// <summary>The spending in one currency (of the accounts): its total and its rows, largest first. Currencies are never converted into each other.</summary>
public record CurrencySpending
{
    public string CurrencyCode { get; init; } = string.Empty;
    public decimal Total       { get; init; }
    public IReadOnlyList<SpendingRow> Rows { get; init; } = [];
}
