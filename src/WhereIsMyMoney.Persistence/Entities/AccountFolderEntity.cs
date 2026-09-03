namespace WhereIsMyMoney.Persistence.Entities;

public class AccountFolderEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }

    public ICollection<AccountEntity> Accounts { get; set; } = [];
}
