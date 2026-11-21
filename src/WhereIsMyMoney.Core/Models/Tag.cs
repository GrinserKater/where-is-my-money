using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Models;

public record Tag
{
    public const int MaxNameLength = TagEntity.MaxNameLength;

    public Guid   Id         { get; init; }
    public string Name       { get; init; } = string.Empty;
    public bool   IsArchived { get; init; }

    public override string ToString() => Name;
}
