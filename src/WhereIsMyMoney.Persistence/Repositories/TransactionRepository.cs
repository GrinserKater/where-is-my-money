using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Exceptions;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Repositories;

public class TransactionRepository(AppDbContext context) : Repository<TransactionEntity>(context)
{
    public async Task<Result<IReadOnlyList<TransactionEntity>>> FetchByAccountAsync(Guid accountId)
    {
        try
        {
            var list = await Set.AsNoTracking()
                .Where(t => t.AccountId == accountId)
                .Include(t => t.Currency)
                .Include(t => t.Category)
                .OrderByDescending(t => t.TransactionDateTicks)
                .ToListAsync();
            return Result<IReadOnlyList<TransactionEntity>>.Success(list);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<TransactionEntity>>.Failure(
                new PersistenceException("Failed to fetch transactions.", ex));
        }
    }

    public async Task<Result<IReadOnlyList<TransactionEntity>>> FetchPagedByAccountAsync(
        Guid accountId, int skip, int take)
    {
        try
        {
            var list = await Set.AsNoTracking()
                .Where(t => t.AccountId == accountId)
                .Include(t => t.Currency)
                .Include(t => t.Category)
                .OrderByDescending(t => t.TransactionDateTicks)
                .Skip(skip)
                .Take(take)
                .ToListAsync();
            return Result<IReadOnlyList<TransactionEntity>>.Success(list);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<TransactionEntity>>.Failure(
                new PersistenceException("Failed to fetch transactions.", ex));
        }
    }

    public async Task<Result<TransactionEntity?>> FetchByIdWithCurrencyAsync(Guid id)
    {
        try
        {
            var entity = await Set.AsNoTracking()
                .Include(t => t.Currency)
                .Include(t => t.Category)
                .FirstOrDefaultAsync(t => t.Id == id);
            return Result<TransactionEntity?>.Success(entity);
        }
        catch (Exception ex)
        {
            return Result<TransactionEntity?>.Failure(
                new PersistenceException("Failed to fetch transaction.", ex));
        }
    }

    public async Task<Result<int>> CountByCategoryAsync(Guid categoryId)
    {
        try
        {
            return Result<int>.Success(await Set.CountAsync(t => t.CategoryId == categoryId));
        }
        catch (Exception ex)
        {
            return Result<int>.Failure(new PersistenceException("Failed to count transactions by category.", ex));
        }
    }

    public async Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCategoryAsync()
    {
        try
        {
            var counts = await Set.AsNoTracking()
                .Where(t => t.CategoryId != null)
                .GroupBy(t => t.CategoryId!.Value)
                .Select(g => new { CategoryId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CategoryId, x => x.Count);
            return Result<IReadOnlyDictionary<Guid, int>>.Success(counts);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyDictionary<Guid, int>>.Failure(
                new PersistenceException("Failed to count transactions per category.", ex));
        }
    }

    public async Task<Result<IReadOnlyDictionary<Guid, decimal>>> FetchTransactionSumsByAccountAsync()
    {
        try
        {
            var sums = await Set.AsNoTracking()
                .GroupBy(t => t.AccountId)
                .Select(g => new
                {
                    AccountId = g.Key,
                    Sum       = g.Sum(t => t.IsDebit ? -t.ConvertedAmount : t.ConvertedAmount)
                })
                .ToDictionaryAsync(x => x.AccountId, x => x.Sum);
            return Result<IReadOnlyDictionary<Guid, decimal>>.Success(sums);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyDictionary<Guid, decimal>>.Failure(
                new PersistenceException("Failed to fetch transaction sums.", ex));
        }
    }
}
