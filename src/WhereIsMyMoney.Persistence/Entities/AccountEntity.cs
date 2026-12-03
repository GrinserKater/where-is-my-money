namespace WhereIsMyMoney.Persistence.Entities;

public class AccountEntity
{
    public const int MaxNameLength = 128;

    /// <summary>Long enough for any standard emoji (the longest one of the Unicode list has 15 UTF-16 units).</summary>
    public const int MaxIconLength = 20;

    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CurrencyCode { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string? Color { get; set; }
    public decimal InitialBalance { get; set; }
    public bool IsHidden { get; set; }
    public bool IsArchived { get; set; }
    public int SortOrder { get; set; }
    public Guid? GroupId { get; set; }

    /// <summary>The application the account was imported from (<see cref="ExternalSources"/>); written once, when it is stored.</summary>
    public string? ExternalSource { get; set; }
    /// <summary>The id of the account in <see cref="ExternalSource"/>; written once, when it is stored.</summary>
    public string? ExternalId { get; set; }

    public CurrencyEntity? Currency { get; set; }
    public AccountGroupEntity? Group { get; set; }
}
