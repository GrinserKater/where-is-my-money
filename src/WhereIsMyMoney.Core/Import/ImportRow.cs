using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Import;

/// <summary>
/// One transaction of an import file as it is written there: the values are typed, but nothing that depends on the
/// account, the currencies or the existing data has been checked yet. A value that could not be read is null and is
/// explained by an entry in <see cref="Errors"/>.
/// </summary>
public sealed record ImportRow
{
    public required int Number { get; init; }

    public TransactionType? Type                { get; init; }
    /// <summary>The date and time as written, without seconds and without any time zone.</summary>
    public DateTime?        Timestamp           { get; init; }
    public decimal?         Total               { get; init; }
    public string?          TransactionCurrency { get; init; }
    public string?          AccountCurrency     { get; init; }
    public decimal?         Ratio               { get; init; }
    public string?          Category            { get; init; }
    public string?          Counterparty        { get; init; }
    public string?          Description         { get; init; }
    public string?          Note                { get; init; }
    public string?          Color               { get; init; }
    public IReadOnlyList<string> Tags           { get; init; } = [];

    public IReadOnlyList<ImportIssue> Errors   { get; init; } = [];
    public IReadOnlyList<ImportIssue> Warnings { get; init; } = [];
}
