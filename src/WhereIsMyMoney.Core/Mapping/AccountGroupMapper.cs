using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Mapping;

public static class AccountGroupMapper
{
    extension(AccountGroupEntity entity)
    {
        public AccountGroup ToModel() => new()
        {
            Id = entity.Id,
            Name = entity.Name,
            SortOrder = entity.SortOrder
        };
    }

    extension(AccountGroup model)
    {
        public AccountGroupEntity ToEntity() => new()
        {
            Id = model.Id,
            Name = model.Name,
            SortOrder = model.SortOrder
        };
    }
}
