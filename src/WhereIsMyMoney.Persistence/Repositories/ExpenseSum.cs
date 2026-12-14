namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>The sum of the expenses of one category (null: the expenses without a category) in one currency of the account.</summary>
public sealed record ExpenseSum(Guid? CategoryId, string CurrencyCode, decimal Total);
