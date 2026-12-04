namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>What the user has chosen in the import window.</summary>
public sealed record DebitAndCreditImportRequest
{
    /// <summary>The accounts of Debit&amp;Credit to import, by their ids there, each with what it becomes. An account that is not here is not imported.</summary>
    public required IReadOnlyDictionary<string, AccountChoice> Accounts { get; init; }

    /// <summary>The first and the last day to import, in the time zone below, both included; no value means no limit.</summary>
    public DateOnly? From { get; init; }
    public DateOnly? To   { get; init; }

    /// <summary>The time zone of the dates: the one of this computer.</summary>
    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Local;
}
