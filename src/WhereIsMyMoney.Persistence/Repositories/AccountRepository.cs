using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Exceptions;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Repositories;

public class AccountRepository(AppDbContext context) : Repository<AccountEntity>(context)
{
    public Task<Result<IReadOnlyList<AccountEntity>>> FetchAllWithDetailsAsync() =>
        FetchAllAsync(a => a.Currency, a => a.Group);

    public Task<Result<AccountEntity?>> FetchByIdWithDetailsAsync(Guid id) =>
        GetByIdAsync(a => a.Id == id, a => a.Currency, a => a.Group);

    private const string TransferType = "Transfer";

    /// <summary>
    /// The other legs of the transfers of the account: the transfer legs in another account that a transfer leg of the account links
    /// to and that link back to it. A leg that links to nothing, a link that is not mutual, a partner in the same account and a
    /// partner that is not a transfer leg (another transaction must never be deleted for a broken link) do not count.
    /// </summary>
    private IQueryable<TransactionEntity> OtherLegsOf(Guid accountId) =>
        from leg in Context.Transactions
        where leg.AccountId == accountId && leg.Type == TransferType
        from other in Context.Transactions
        where other.Id == leg.LinkedTransactionId && other.Type == TransferType
              && other.AccountId != accountId && other.LinkedTransactionId == leg.Id
        select other;

    /// <summary>What deleting the account would delete; null when there is no such account.</summary>
    public async Task<Result<AccountDeletionImpact?>> FetchDeletionImpactAsync(Guid accountId)
    {
        try
        {
            if (!await Set.AsNoTracking().AnyAsync(a => a.Id == accountId))
                return Result<AccountDeletionImpact?>.Success(null);

            var transactions = await Context.Transactions.AsNoTracking().CountAsync(t => t.AccountId == accountId);
            var legs = await OtherLegsOf(accountId).AsNoTracking()
                .GroupBy(l => l.AccountId)
                .Select(g => new { AccountId = g.Key, Legs = g.Count() })
                .ToListAsync();
            var ids   = legs.Select(l => l.AccountId).ToList();
            var names = await Set.AsNoTracking().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.Name);

            return Result<AccountDeletionImpact?>.Success(new AccountDeletionImpact(
                transactions, legs.Select(l => new AccountLegs(l.AccountId, names[l.AccountId], l.Legs)).ToList()));
        }
        catch (Exception ex)
        {
            return Result<AccountDeletionImpact?>.Failure(new PersistenceException("Failed to describe the deletion of the account.", ex));
        }
    }

    /// <summary>
    /// Deletes the account with its transactions (the database does it) and the other legs of its transfers, in one save: all
    /// or nothing.
    /// </summary>
    public async Task<Result> DeleteWithTransferPartnersAsync(AccountEntity entity)
    {
        try
        {
            Context.ChangeTracker.Clear();
            Context.Transactions.RemoveRange(await OtherLegsOf(entity.Id).ToListAsync());
            Set.Remove(entity);
            await Context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            Context.ChangeTracker.Clear();
            return Result.Failure(new PersistenceException("Failed to delete the account.", ex));
        }
    }
}
