using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Persistence.Mapping;

public static class AccountMapper
{
    extension(AccountEntity entity)
    {
        public Account ToModel() => new()
        {
            Id = entity.Id,
            Name = entity.Name,
            Currency = entity.Currency.ToModel(),
            Icon = entity.Icon,
            InitialBalance = entity.InitialBalance,
            IsHidden = entity.IsHidden,
            IsArchived = entity.IsArchived,
            SortOrder = entity.SortOrder,
            Folder = entity.Folder?.ToModel()
        };
    }
}
