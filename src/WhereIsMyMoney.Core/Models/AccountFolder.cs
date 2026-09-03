namespace WhereIsMyMoney.Core.Models;

public record AccountFolder
{
    public static readonly AccountFolder Empty = new();

    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public int SortOrder { get; init; }
}
