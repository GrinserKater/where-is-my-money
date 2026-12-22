namespace WhereIsMyMoney.Core.Reports;

/// <summary>The money spent and the money received in one currency (of the accounts); currencies are never converted into each other.</summary>
public record BalanceFacet
{
    public string  CurrencyCode { get; init; } = string.Empty;

    /// <summary>The expenses added up.</summary>
    public decimal Spent        { get; init; }

    /// <summary>The income added up.</summary>
    public decimal Received     { get; init; }

    /// <summary>The money received less the money spent: positive when more came in than went out.</summary>
    public decimal Difference => Received - Spent;
}
