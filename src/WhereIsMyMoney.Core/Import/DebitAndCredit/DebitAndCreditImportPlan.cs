using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>
/// One thing that is left out of an import or cannot be imported, as the summary and the log tell it. Everything but
/// <paramref name="Reason"/> is empty when it is not about one transaction (an account, or a row that could not be read).
/// </summary>
/// <param name="Account">The name of the account in Debit&amp;Credit.</param>
/// <param name="Date">The date and time of the transaction in the local time zone.</param>
/// <param name="Amount">The amount as Debit&amp;Credit has it (an expense is negative).</param>
public sealed record DebitAndCreditIssue(string? Account, DateTimeOffset? Date, decimal? Amount, string Reason);

/// <summary>Transfers of an account to or from an account that is not selected; they would be left out.</summary>
public sealed record TransferNote(DebitAndCreditAccount OtherAccount, int Count);

/// <summary>An account of Debit&amp;Credit in the preview: its numbers, and what is wrong with it if it cannot be imported.</summary>
public sealed record DebitAndCreditAccountPlan
{
    public required DebitAndCreditAccount Source { get; init; }
    public bool IsSelected { get; init; }

    /// <summary>What it becomes; null when it is not selected.</summary>
    public AccountChoice? Choice { get; init; }

    /// <summary>Why the transactions of the account cannot be imported (for example, its currency is not known); null when nothing is wrong.</summary>
    public string? Problem { get; init; }

    /// <summary>How many transactions the account has in the range (every leg of a transfer counts), and how many of them are in WIMM already.</summary>
    public int TransactionCount     { get; init; }
    public int AlreadyImportedCount { get; init; }

    /// <summary>The accounts that are not selected and have transfers with this one that would be left out; empty for an account that is not selected.</summary>
    public IReadOnlyList<TransferNote> UnselectedTransfers { get; init; } = [];
}

/// <summary>What an import from Debit&amp;Credit would do: a preview, nothing is stored.</summary>
public sealed record DebitAndCreditImportPlan
{
    /// <summary>Every account of Debit&amp;Credit, selected or not, in the order of the original.</summary>
    public IReadOnlyList<DebitAndCreditAccountPlan> Accounts { get; init; } = [];

    public IReadOnlyList<Account> NewAccounts { get; init; } = [];

    /// <summary>The transactions to store, not stamped with the time of the import yet.</summary>
    public IReadOnlyList<Transaction> Transactions { get; init; } = [];

    /// <summary>The categories to create, a parent before its subcategories; the same as "Parent > Child" in <see cref="NewCategoryPaths"/>.</summary>
    public IReadOnlyList<Category> NewCategories { get; init; } = [];
    public IReadOnlyList<string>   NewCategoryPaths { get; init; } = [];
    public IReadOnlyList<Counterparty> NewCounterparties { get; init; } = [];
    public IReadOnlyList<Tag>          NewTags           { get; init; } = [];

    /// <summary>Transactions of the selected accounts and the range that are in WIMM already.</summary>
    public int AlreadyImportedCount { get; init; }

    /// <summary>Transfers left out because the other account was not selected (a transfer counts once).</summary>
    public int OmittedTransferCount { get; init; }

    /// <summary>What is left out for a reason that is no fault of the data, and what cannot be imported because of the data.</summary>
    public IReadOnlyList<DebitAndCreditIssue> Omitted { get; init; } = [];
    public IReadOnlyList<DebitAndCreditIssue> Errors  { get; init; } = [];

    /// <summary>The first and the last day of all the transactions of the original, in the local time zone; the default range.</summary>
    public DateOnly? FirstDate { get; init; }
    public DateOnly? LastDate  { get; init; }
}
