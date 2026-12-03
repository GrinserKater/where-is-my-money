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
            Color = entity.Color,
            InitialBalance = entity.InitialBalance,
            IsHidden = entity.IsHidden,
            IsArchived = entity.IsArchived,
            SortOrder = entity.SortOrder,
            Group = entity.Group?.ToModel(),
            ExternalSource = entity.ExternalSource,
            ExternalId = entity.ExternalId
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
            Color = model.Color,
            InitialBalance = model.InitialBalance,
            IsHidden = model.IsHidden,
            IsArchived = model.IsArchived,
            SortOrder = model.SortOrder,
            GroupId = model.Group?.Id,
            ExternalSource = model.ExternalSource,
            ExternalId = model.ExternalId
        };
    }
}
