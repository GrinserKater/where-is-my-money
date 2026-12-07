namespace WhereIsMyMoney.Core.Models;

/// <summary>An account that has the other legs of transfers of the account that is deleted, and how many of them.</summary>
public sealed record AccountLegCount(Guid AccountId, string AccountName, int Legs);

/// <summary>What deleting an account would delete besides the account itself.</summary>
/// <param name="TransactionCount">All the transactions of the account, the legs of its transfers too.</param>
/// <param name="OtherAccounts">The accounts that have the other legs of its transfers (these legs are deleted too), by name.</param>
public sealed record AccountDeletionInfo(int TransactionCount, IReadOnlyList<AccountLegCount> OtherAccounts)
{
    /// <summary>How many of the transactions are transfers whose other leg is in another account.</summary>
    public int TransferCount => OtherAccounts.Sum(a => a.Legs);
}
