using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Exceptions;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>Stores what an import adds to several kinds of data in one go.</summary>
public class TransactionImportRepository(AppDbContext context)
{
    /// <summary>
    /// Stores the transactions together with the categories, counterparties and tags created for them, in one save:
    /// either everything is stored or nothing is.
    /// </summary>
    public async Task<Result> SaveAsync(
        IEnumerable<CategoryEntity> categories,
        IEnumerable<CounterpartyEntity> counterparties,
        IEnumerable<TagEntity> tags,
        IEnumerable<TransactionEntity> transactions)
    {
        try
        {
            context.ChangeTracker.Clear();
            await context.Categories.AddRangeAsync(categories);
            await context.Counterparties.AddRangeAsync(counterparties);
            await context.Tags.AddRangeAsync(tags);
            await context.Transactions.AddRangeAsync(transactions);
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            context.ChangeTracker.Clear();
            return Result.Failure(new PersistenceException("Failed to import the transactions.", ex));
        }
    }
}
