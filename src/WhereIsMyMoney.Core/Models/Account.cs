using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Models;

public record Account
{
    public const int MaxNameLength = AccountEntity.MaxNameLength;

    public static readonly Account Empty = new();

    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public Currency Currency { get; init; } = Currency.Empty;
    public string? Icon { get; init; }
    public string? Color { get; init; }
    public decimal InitialBalance { get; init; }
    public bool IsHidden { get; init; }
    public bool IsArchived { get; init; }
    public int SortOrder { get; init; }
    public AccountGroup? Group { get; init; }
}
