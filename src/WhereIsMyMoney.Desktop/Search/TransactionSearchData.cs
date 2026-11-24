namespace WhereIsMyMoney.Desktop.Search;

/// <summary>What the search looks at in one transaction.</summary>
/// <param name="Texts">Description, note, category, counterparty, tags and (for a transfer) the other account.</param>
/// <param name="Amounts">The amounts of the transaction without their sign (the shown one and the original one).</param>
public sealed record TransactionSearchData(IReadOnlyList<string> Texts, IReadOnlyList<decimal> Amounts);
