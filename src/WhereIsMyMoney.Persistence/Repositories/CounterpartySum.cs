namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>The sum of the transactions of one type at one counterparty (null: the transactions without a counterparty) in one currency of the account.</summary>
public sealed record CounterpartySum(Guid? CounterpartyId, string CurrencyCode, decimal Total);
