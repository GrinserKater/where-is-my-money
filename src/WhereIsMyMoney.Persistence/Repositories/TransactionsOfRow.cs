using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>
/// The transactions that make up one row of a report: one page of them, newest first, and what the whole row counts, whatever the page is
/// (<paramref name="Count"/> transactions, <paramref name="Total"/> in the currency of the account, which is the amount of the row).
/// </summary>
public sealed record TransactionsOfRow(IReadOnlyList<TransactionEntity> Items, int Count, decimal Total);
