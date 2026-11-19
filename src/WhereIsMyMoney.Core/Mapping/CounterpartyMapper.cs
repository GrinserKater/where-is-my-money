using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Mapping;

public static class CounterpartyMapper
{
    extension(CounterpartyEntity entity)
    {
        public Counterparty ToModel() => new()
        {
            Id         = entity.Id,
            Name       = entity.Name,
            Kind       = Enum.Parse<CounterpartyKind>(entity.Kind),
            IsArchived = entity.IsArchived,
        };
    }

    extension(Counterparty model)
    {
        public CounterpartyEntity ToEntity() => new()
        {
            Id         = model.Id,
            Name       = model.Name,
            Kind       = model.Kind.ToString(),
            IsArchived = model.IsArchived,
        };
    }
}
