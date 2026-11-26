using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Import;

/// <summary>What the planner needs to know besides the file: the account and the data that already exist.</summary>
public sealed record ImportContext
{
    public required Account Account { get; init; }

    public IReadOnlyList<Currency>     Currencies     { get; init; } = [];
    public IReadOnlyList<Category>     Categories     { get; init; } = [];
    public IReadOnlyList<Counterparty> Counterparties { get; init; } = [];
    public IReadOnlyList<Tag>          Tags           { get; init; } = [];

    /// <summary>The time zone in which the dates of the file are meant (the one of this computer).</summary>
    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Local;
}
