using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Mapping;

public static class AccountMapper
{
    extension(AccountEntity entity)
    {
        public Account ToModel() => new()
        {
            Id = entity.Id,
            Name = entity.Name,
            Currency = entity.Currency?.ToModel() ?? Currency.Empty,
            Icon = entity.Icon,
            InitialBalance = entity.InitialBalance,
            IsHidden = entity.IsHidden,
            IsArchived = entity.IsArchived,
            SortOrder = entity.SortOrder,
            Folder = entity.Folder?.ToModel()
        };
    }

    extension(Account model)
    {
        public AccountEntity ToEntity() => new()
        {
            Id = model.Id,
            Name = model.Name,
            CurrencyCode = model.Currency.Code,
            Icon = model.Icon,
            InitialBalance = model.InitialBalance,
            IsHidden = model.IsHidden,
            IsArchived = model.IsArchived,
            SortOrder = model.SortOrder,
            FolderId = model.Folder?.Id
        };
    }
}
