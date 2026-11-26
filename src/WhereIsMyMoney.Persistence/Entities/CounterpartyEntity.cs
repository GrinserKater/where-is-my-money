namespace WhereIsMyMoney.Persistence.Entities;

public class CounterpartyEntity
{
    public const int MaxNameLength = 128;

    public Guid   Id         { get; set; }
    public string Name       { get; set; } = string.Empty;
    public string Kind       { get; set; } = string.Empty;
    public bool   IsArchived { get; set; }
}
