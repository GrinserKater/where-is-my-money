using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Models;

public record Counterparty
{
    public const int MaxNameLength = CounterpartyEntity.MaxNameLength;

    public Guid             Id         { get; init; }
    public string           Name       { get; init; } = string.Empty;
    public CounterpartyKind Kind       { get; init; }
    public bool             IsArchived { get; init; }

    public override string ToString() => Name;
}
