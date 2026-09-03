using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Exceptions;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Repositories;

public class Repository<T>(AppDbContext context) where T : class
{
    protected readonly DbSet<T> Set = context.Set<T>();

    public async Task<Result<IReadOnlyList<T>>> FetchAllAsync()
    {
        try
        {
            return Result<IReadOnlyList<T>>.Success(await Set.ToListAsync());
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<T>>.Failure(new PersistenceException("Failed to fetch entities.", ex));
        }
    }

    public async Task<Result<T?>> GetByIdAsync<TKey>(TKey id)
    {
        try
        {
            return Result<T?>.Success(await Set.FindAsync(id));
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

    public async Task<Result> UpdateAsync(T entity)
    {
        try
        {
            Set.Update(entity);
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            return Result.Failure(new PersistenceException("Failed to update entity.", ex));
        }
    }

    public async Task<Result> DeleteAsync(T entity)
    {
        try
        {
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
