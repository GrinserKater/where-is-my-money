using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Exceptions;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Repositories;

public class Repository<T>(AppDbContext context) where T : class
{
    protected readonly DbSet<T> Set = context.Set<T>();

    protected AppDbContext Context => context;

    public async Task<Result<IReadOnlyList<T>>> FetchAllAsync(
        params Expression<Func<T, object?>>[] includes)
    {
        try
        {
            var query = Set.AsNoTracking().AsQueryable();
            foreach (var include in includes)
                query = query.Include(include);

            return Result<IReadOnlyList<T>>.Success(await query.ToListAsync());
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<T>>.Failure(new PersistenceException("Failed to fetch entities.", ex));
        }
    }

    public async Task<Result<T?>> GetByIdAsync(
        Expression<Func<T, bool>> predicate,
        params Expression<Func<T, object?>>[] includes)
    {
        try
        {
            var query = Set.AsNoTracking().AsQueryable();
            foreach (var include in includes)
                query = query.Include(include);
            return Result<T?>.Success(await query.FirstOrDefaultAsync(predicate));
        }
        catch (Exception ex)
        {
            return Result<T?>.Failure(new PersistenceException("Failed to fetch entity.", ex));
        }
    }

    public async Task<Result> AddAsync(T entity)
    {
        try
        {
            await Set.AddAsync(entity);
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            return Result.Failure(new PersistenceException("Failed to add entity.", ex));
        }
    }

    /// <summary>Adds all entities in one save: either all are stored or none.</summary>
    public async Task<Result> AddRangeAsync(IEnumerable<T> entities)
    {
        try
        {
            await Set.AddRangeAsync(entities);
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            context.ChangeTracker.Clear();
            return Result.Failure(new PersistenceException("Failed to add entities.", ex));
        }
    }

    /// <summary>Removes all entities in one save: either all are removed or none.</summary>
    public async Task<Result> DeleteRangeAsync(IEnumerable<T> entities)
    {
        try
        {
            context.ChangeTracker.Clear();
            Set.RemoveRange(entities);
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            context.ChangeTracker.Clear();
            return Result.Failure(new PersistenceException("Failed to delete entities.", ex));
        }
    }

    public virtual async Task<Result> UpdateAsync(T entity)
    {
        try
        {
            context.ChangeTracker.Clear();
            Set.Update(entity);
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            return Result.Failure(new PersistenceException("Failed to update entity.", ex));
        }
    }

    public async Task<Result> UpdateRangeAsync(IEnumerable<T> entities)
    {
        try
        {
            context.ChangeTracker.Clear();
            Set.UpdateRange(entities);
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            return Result.Failure(new PersistenceException("Failed to update entities.", ex));
        }
    }

    public async Task<Result> DeleteAsync(T entity)
    {
        try
        {
            context.ChangeTracker.Clear();
            Set.Remove(entity);
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            return Result.Failure(new PersistenceException("Failed to delete entity.", ex));
        }
    }
}
