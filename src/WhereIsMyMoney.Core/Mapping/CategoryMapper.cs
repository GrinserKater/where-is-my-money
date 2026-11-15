using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Core.Mapping;

public static class CategoryMapper
{
    extension(CategoryEntity entity)
    {
        public Category ToModel() => new()
        {
            Id         = entity.Id,
            Name       = entity.Name,
            ParentId   = entity.ParentId,
            IsArchived = entity.IsArchived,
        };
    }

    extension(Category model)
    {
        public CategoryEntity ToEntity() => new()
        {
            Id         = model.Id,
            Name       = model.Name,
            ParentId   = model.ParentId,
            IsArchived = model.IsArchived,
        };
    }
}
