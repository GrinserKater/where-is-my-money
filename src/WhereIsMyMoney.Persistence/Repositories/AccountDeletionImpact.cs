namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>How many legs of the transfers of an account are in another account (those legs are deleted with the account).</summary>
public sealed record AccountLegs(Guid AccountId, string AccountName, int Legs);

/// <summary>What deleting an account would delete besides the account: its transactions, and the other legs of its transfers.</summary>
/// <param name="TransactionCount">All the transactions of the account, the legs of its transfers too.</param>
/// <param name="OtherLegs">The accounts that have the other legs of the transfers of the account, with the number of those legs.</param>
public sealed record AccountDeletionImpact(int TransactionCount, IReadOnlyList<AccountLegs> OtherLegs);
