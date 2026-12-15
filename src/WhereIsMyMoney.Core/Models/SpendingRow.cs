namespace WhereIsMyMoney.Core.Models;

/// <summary>A row of a report of spending: what was spent on one category (or at one counterparty), and its share of all the spending in the currency.</summary>
public record SpendingRow
{
    public const string NoCategoryName = "No category";
    public const string NoPayeeName    = "No payee";

    /// <summary>The category (or the counterparty) of the row; null for the spending without one.</summary>
    public Guid?   Id     { get; init; }
    public string  Name   { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    /// <summary>The fraction of the total of the currency, from 0 to 1 (0.25 is 25%); not rounded.</summary>
    public decimal Share  { get; init; }
}
