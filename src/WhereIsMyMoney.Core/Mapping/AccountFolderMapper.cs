using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Mapping;

public static class AccountFolderMapper
{
    extension(AccountFolderEntity entity)
    {
        public AccountFolder ToModel() => new()
        {
            Id = entity.Id,
            Name = entity.Name,
            SortOrder = entity.SortOrder
        };
    }
}
