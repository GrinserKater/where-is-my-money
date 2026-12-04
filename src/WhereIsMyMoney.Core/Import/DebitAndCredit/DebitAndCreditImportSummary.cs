namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>What an import did, for the window after it. <see cref="LogPath"/> is set when a log was written.</summary>
public sealed record DebitAndCreditImportSummary
{
    public int Imported        { get; init; }
    public int AlreadyImported { get; init; }

    /// <summary>The number of things that were left out: a transaction, a transfer, or a whole account (the log tells how many transactions it had).</summary>
    public int Omitted          { get; init; }
    public int OmittedTransfers { get; init; }
    public int Errors           { get; init; }

    public int NewAccounts       { get; init; }
    public int NewCategories     { get; init; }
    public int NewCounterparties { get; init; }
    public int NewTags           { get; init; }

    /// <summary>The log of this import; null when there was nothing to tell, or when it could not be written (<see cref="LogError"/> says why).</summary>
    public string? LogPath  { get; init; }
    public string? LogError { get; init; }

    /// <summary>The numbers of a plan, as they are when it has been done.</summary>
    public static DebitAndCreditImportSummary FromPlan(DebitAndCreditImportPlan plan) => new()
    {
        Imported          = plan.Transactions.Count,
        AlreadyImported   = plan.AlreadyImportedCount,
        Omitted           = plan.Omitted.Count,
        OmittedTransfers  = plan.OmittedTransferCount,
        Errors            = plan.Errors.Count,
        NewAccounts       = plan.NewAccounts.Count,
        NewCategories     = plan.NewCategories.Count,
        NewCounterparties = plan.NewCounterparties.Count,
        NewTags           = plan.NewTags.Count,
    };
}
