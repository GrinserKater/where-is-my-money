namespace WhereIsMyMoney.Persistence.Entities;

public class AccountEntity
{
    public const int MaxNameLength = 128;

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

    public CurrencyEntity? Currency { get; set; }
    public AccountGroupEntity? Group { get; set; }
}
