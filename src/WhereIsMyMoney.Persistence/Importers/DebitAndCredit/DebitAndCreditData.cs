namespace WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

public enum DebitAndCreditTransactionType
{
    Expense,
    Income,
    Transfer,
    /// <summary>A type this reader does not know; the planner reports such a transaction as omitted.</summary>
    Unknown,
}

/// <summary>An account of Debit&amp;Credit. <paramref name="Id"/> is its UUID.</summary>
public record DebitAndCreditAccount(string Id, string Name, string CurrencyCode, bool IsHidden);

/// <summary>
/// A transaction of Debit&amp;Credit, as it is stored there: <paramref name="Amount"/> keeps its sign (an expense is negative; of the
/// two legs of a transfer the one that leaves its account is negative), <paramref name="Date"/> is in UTC,
/// <paramref name="CategoryPath"/> goes from the root category to the one of the transaction. <paramref name="Id"/> is its UUID,
/// <paramref name="LinkedTransactionId"/> the UUID of the other leg of a transfer.
/// </summary>
public record DebitAndCreditTransaction(
    string Id,
    string AccountId,
    DebitAndCreditTransactionType Type,
    decimal Amount,
    DateTimeOffset Date,
    IReadOnlyList<string> CategoryPath,
    string? Payee,
    string? Description,
    string? Notes,
    string? Tag,
    string? LinkedTransactionId,
    bool IsUpcoming);

/// <summary>
/// What was read from the database of Debit&amp;Credit. Not in it: accounts and transactions that D&amp;C has marked as deleted.
/// <see cref="SkippedRows"/> are the rows that cannot be used (a missing id, date, amount or account), each as a text for the log.
/// </summary>
public record DebitAndCreditData(
    IReadOnlyList<DebitAndCreditAccount> Accounts,
    IReadOnlyList<DebitAndCreditTransaction> Transactions,
    IReadOnlyList<string> SkippedRows)
{
    /// <summary>The earliest and the latest date of the transactions; null when there are none.</summary>
    public DateTimeOffset? FirstDate => Transactions.Count == 0 ? null : Transactions.Min(t => t.Date);

    public DateTimeOffset? LastDate => Transactions.Count == 0 ? null : Transactions.Max(t => t.Date);
}
