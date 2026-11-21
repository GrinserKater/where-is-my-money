using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Mapping;

public static class TagMapper
{
    extension(TagEntity entity)
    {
        public Tag ToModel() => new()
        {
            Id         = entity.Id,
            Name       = entity.Name,
            IsArchived = entity.IsArchived,
        };
    }

    extension(Tag model)
    {
        public TagEntity ToEntity() => new()
        {
            Id         = model.Id,
            Name       = model.Name,
            IsArchived = model.IsArchived,
        };
    }
}
