using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Models;

public record Account
{
    public const int MaxNameLength = AccountEntity.MaxNameLength;
    public const int MaxIconLength = AccountEntity.MaxIconLength;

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
    /// <summary>The application the account was imported from, and its id there; set only by an import, never edited.</summary>
    public string? ExternalSource { get; init; }
    public string? ExternalId { get; init; }
}
