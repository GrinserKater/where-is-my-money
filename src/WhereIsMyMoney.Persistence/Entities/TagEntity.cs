namespace WhereIsMyMoney.Persistence.Entities;

public class TagEntity
{
    public const int MaxNameLength = 25;

    public Guid   Id         { get; set; }
    public string Name       { get; set; } = string.Empty;
    public bool   IsArchived { get; set; }
}
