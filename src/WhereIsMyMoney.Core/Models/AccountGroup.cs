using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Models;

public record AccountGroup
{
    public const int MaxNameLength = AccountGroupEntity.MaxNameLength;

    public static readonly AccountGroup Empty = new();

    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public int SortOrder { get; init; }

    public override string ToString() => Name;
}
