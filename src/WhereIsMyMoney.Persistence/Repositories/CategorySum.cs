namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>The sum of the transactions of one type in one category (null: the transactions without a category) in one currency of the account.</summary>
public sealed record CategorySum(Guid? CategoryId, string CurrencyCode, decimal Total);
