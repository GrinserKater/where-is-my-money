namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>The sum of the expenses at one counterparty (null: the expenses without a counterparty) in one currency of the account.</summary>
public sealed record CounterpartyExpenseSum(Guid? CounterpartyId, string CurrencyCode, decimal Total);
