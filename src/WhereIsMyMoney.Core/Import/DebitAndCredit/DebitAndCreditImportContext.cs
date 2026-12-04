using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>What the planner needs to know of WIMM: what already exists, and what was imported from Debit&amp;Credit before.</summary>
public sealed record DebitAndCreditImportContext
{
    public IReadOnlyList<Account>      Accounts       { get; init; } = [];
    public IReadOnlyList<Currency>     Currencies     { get; init; } = [];
    public IReadOnlyList<Category>     Categories     { get; init; } = [];
    public IReadOnlyList<Counterparty> Counterparties { get; init; } = [];
    public IReadOnlyList<Tag>          Tags           { get; init; } = [];

    /// <summary>The ids in Debit&amp;Credit of the transactions that are in WIMM already.</summary>
    public IReadOnlySet<string> ImportedTransactionIds { get; init; } = new HashSet<string>();
}
