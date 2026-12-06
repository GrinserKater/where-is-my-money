using Microsoft.EntityFrameworkCore;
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
    public Task<Result> SaveAsync(
        IEnumerable<CategoryEntity> categories,
        IEnumerable<CounterpartyEntity> counterparties,
        IEnumerable<TagEntity> tags,
        IEnumerable<TransactionEntity> transactions) =>
        SaveAsync([], categories, counterparties, tags, transactions);

    /// <summary>
    /// Stores new accounts together with their transactions and the categories, counterparties and tags created for them, in
    /// one save: either everything is stored or nothing is (also when an external id is there already).
    /// </summary>
    public async Task<Result> SaveAsync(
        IEnumerable<AccountEntity> accounts,
        IEnumerable<CategoryEntity> categories,
        IEnumerable<CounterpartyEntity> counterparties,
        IEnumerable<TagEntity> tags,
        IEnumerable<TransactionEntity> transactions)
    {
        try
        {
            context.ChangeTracker.Clear();
            await context.Accounts.AddRangeAsync(accounts);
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

    /// <summary>The ids in <paramref name="source"/> (see <see cref="ExternalSources"/>) of the transactions that were imported from it.</summary>
    public async Task<Result<IReadOnlySet<string>>> FetchImportedIdsAsync(string source)
    {
        try
        {
            var ids = await context.Transactions.AsNoTracking()
                .Where(t => t.ExternalSource == source && t.ExternalId != null)
                .Select(t => t.ExternalId!)
                .ToListAsync();
            return Result<IReadOnlySet<string>>.Success(ids.ToHashSet());
        }
        catch (Exception ex)
        {
            return Result<IReadOnlySet<string>>.Failure(new PersistenceException("Failed to fetch the imported transactions.", ex));
        }
    }
}
