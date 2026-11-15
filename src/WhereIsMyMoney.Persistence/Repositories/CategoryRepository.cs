using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Exceptions;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Repositories;

public class CategoryRepository(AppDbContext context) : Repository<CategoryEntity>(context)
{
    public async Task<Result<bool>> HasChildrenAsync(Guid parentId)
    {
        try
        {
            return Result<bool>.Success(await Set.AnyAsync(c => c.ParentId == parentId));
        }
        catch (Exception ex)
        {
            return Result<bool>.Failure(new PersistenceException("Failed to check subcategories.", ex));
        }
    }

    public async Task<Result<bool>> HasActiveChildrenAsync(Guid parentId)
    {
        try
        {
            return Result<bool>.Success(await Set.AnyAsync(c => c.ParentId == parentId && !c.IsArchived));
        }
        catch (Exception ex)
        {
            return Result<bool>.Failure(new PersistenceException("Failed to check active subcategories.", ex));
        }
    }
}
