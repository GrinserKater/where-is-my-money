using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Models;

public record Category
{
    public const int MaxNameLength = CategoryEntity.MaxNameLength;

    public static readonly Category Empty = new();

    public Guid   Id       { get; init; }
    public string Name     { get; init; } = string.Empty;
    public Guid?  ParentId { get; init; }
    public bool   IsArchived { get; init; }

    public override string ToString() => Name;
}
