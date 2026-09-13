using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Mapping;

public static class CurrencyMapper
{
    extension(CurrencyEntity entity)
    {
        public Currency ToModel() => new()
        {
            Code = entity.Code,
            Name = entity.Name,
            Symbol = entity.Symbol
        };
    }
}
