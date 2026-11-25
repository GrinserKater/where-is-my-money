namespace WhereIsMyMoney.Persistence.Entities;

public class CategoryEntity
{
    public const int MaxNameLength = 128;

    public Guid   Id       { get; set; }
    public string Name     { get; set; } = string.Empty;
    public Guid?  ParentId { get; set; }
    public bool   IsArchived { get; set; }

    public CategoryEntity?             Parent   { get; set; }
    public ICollection<CategoryEntity> Children { get; set; } = [];
}
