namespace WhereIsMyMoney.Core.Reports;

/// <summary>A row of a report: the amount of one category (or counterparty), and its share of the total in the currency.</summary>
public record FacetRow
{
    public const string NoCategoryName = "No category";
    public const string NoPayeeName    = "No payee";
    public const string NoPayerName    = "No payer";

    /// <summary>The category (or the counterparty) of the row; null for the amounts without one.</summary>
    public Guid?   Id     { get; init; }
    public string  Name   { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    /// <summary>The fraction of the total of the currency, from 0 to 1 (0.25 is 25%); not rounded.</summary>
    public decimal Share  { get; init; }
}
