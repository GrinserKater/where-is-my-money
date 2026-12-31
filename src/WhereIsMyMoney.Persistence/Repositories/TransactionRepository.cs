using System.Linq.Expressions;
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
                .Include(t => t.TransactionTags)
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
                .Include(t => t.TransactionTags)
                .OrderByDescending(t => t.TransactionDateTicks)
                .ThenBy(t => t.Id)   // the transactions of one moment keep their place, so no row repeats or is lost between two pages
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

    /// <summary>The account of each of the given transactions (id → account id); unknown ids are left out.</summary>
    public async Task<Result<IReadOnlyDictionary<Guid, Guid>>> FetchAccountIdsAsync(IReadOnlyCollection<Guid> transactionIds)
    {
        try
        {
            var map = await Set.AsNoTracking()
                .Where(t => transactionIds.Contains(t.Id))
                .Select(t => new { t.Id, t.AccountId })
                .ToDictionaryAsync(t => t.Id, t => t.AccountId);
            return Result<IReadOnlyDictionary<Guid, Guid>>.Success(map);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyDictionary<Guid, Guid>>.Failure(
                new PersistenceException("Failed to fetch transaction accounts.", ex));
        }
    }

    public async Task<Result<TransactionEntity?>> FetchByIdWithCurrencyAsync(Guid id)
    {
        try
        {
            var entity = await Set.AsNoTracking()
                .Include(t => t.Currency)
                .Include(t => t.Category)
                .Include(t => t.TransactionTags)
                .FirstOrDefaultAsync(t => t.Id == id);
            return Result<TransactionEntity?>.Success(entity);
        }
        catch (Exception ex)
        {
            return Result<TransactionEntity?>.Failure(
                new PersistenceException("Failed to fetch transaction.", ex));
        }
    }

    /// <summary>Saves the transaction and replaces the set of its tag links with the one on <paramref name="entity"/>.</summary>
    public override async Task<Result> UpdateAsync(TransactionEntity entity)
    {
        var links = entity.TransactionTags;
        try
        {
            Context.ChangeTracker.Clear();
            entity.TransactionTags = [];
            Set.Update(entity);

            var linkSet  = Context.Set<TransactionTagEntity>();
            var existing = await linkSet.Where(l => l.TransactionId == entity.Id).ToListAsync();
            linkSet.RemoveRange(existing.Where(e => links.All(l => l.TagId != e.TagId)));
            linkSet.AddRange(links
                .Where(l => existing.All(e => e.TagId != l.TagId))
                .Select(l => new TransactionTagEntity { TransactionId = entity.Id, TagId = l.TagId }));

            await Context.SaveChangesAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            return Result.Failure(new PersistenceException("Failed to update entity.", ex));
        }
    }

    public async Task<Result<int>> CountByTagAsync(Guid tagId)
    {
        try
        {
            return Result<int>.Success(await Context.Set<TransactionTagEntity>().CountAsync(l => l.TagId == tagId));
        }
        catch (Exception ex)
        {
            return Result<int>.Failure(new PersistenceException("Failed to count transactions by tag.", ex));
        }
    }

    public async Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByTagAsync()
    {
        try
        {
            var counts = await Context.Set<TransactionTagEntity>().AsNoTracking()
                .GroupBy(l => l.TagId)
                .Select(g => new { TagId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.TagId, g => g.Count);
            return Result<IReadOnlyDictionary<Guid, int>>.Success(counts);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyDictionary<Guid, int>>.Failure(
                new PersistenceException("Failed to count transactions per tag.", ex));
        }
    }

    public Task<Result<int>> CountByCategoryAsync(Guid categoryId) =>
        CountAsync(t => t.CategoryId == categoryId, "category");

    public Task<Result<int>> CountByCounterpartyAsync(Guid counterpartyId) =>
        CountAsync(t => t.CounterpartyId == counterpartyId, "counterparty");

    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCategoryAsync() =>
        FetchCountsAsync(t => t.CategoryId, "category");

    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCounterpartyAsync() =>
        FetchCountsAsync(t => t.CounterpartyId, "counterparty");

    private async Task<Result<int>> CountAsync(Expression<Func<TransactionEntity, bool>> predicate, string owner)
    {
        try
        {
            return Result<int>.Success(await Set.CountAsync(predicate));
        }
        catch (Exception ex)
        {
            return Result<int>.Failure(new PersistenceException($"Failed to count transactions by {owner}.", ex));
        }
    }

    private async Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsAsync(
        Expression<Func<TransactionEntity, Guid?>> owner, string ownerName)
    {
        try
        {
            var groups = await Set.AsNoTracking()
                .GroupBy(owner)
                .Select(g => new { OwnerId = g.Key, Count = g.Count() })
                .ToListAsync();
            var counts = groups
                .Where(g => g.OwnerId.HasValue)
                .ToDictionary(g => g.OwnerId!.Value, g => g.Count);
            return Result<IReadOnlyDictionary<Guid, int>>.Success(counts);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyDictionary<Guid, int>>.Failure(
                new PersistenceException($"Failed to count transactions per {ownerName}.", ex));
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

    /// <summary>
    /// The sums of the transactions of one type (such as "Expense" or "Income"), one per category (null: no category) and per currency
    /// of the account: the reports by category. Only that type counts (not the others, such as transfers or balance adjustments),
    /// in the currency of the account, whatever the account is. Only the transactions of the period count: from
    /// <paramref name="fromTicks"/> (included) to <paramref name="toTicks"/> (not included), both in UTC ticks, an end that is null being no limit.
    /// Only the transactions of the chosen <paramref name="categories"/> count (see <see cref="TransactionCategoryFilter"/>) and of the chosen
    /// <paramref name="accountIds"/> (hidden and archived accounts too) and with the chosen <paramref name="tags"/> (see
    /// <see cref="TransactionTagFilter"/>) and in the chosen <paramref name="currencyCodes"/> (the currency of the account); null or empty is no filter.
    /// </summary>
    public async Task<Result<IReadOnlyList<CategorySum>>> FetchSumsByCategoryAsync(
        string type, long? fromTicks = null, long? toTicks = null, TransactionCategoryFilter? categories = null,
        IReadOnlyCollection<Guid>? accountIds = null, TransactionTagFilter? tags = null, IReadOnlyCollection<string>? currencyCodes = null)
    {
        try
        {
            var sums = await InCurrencies(InTags(InAccounts(InCategories(InPeriod(Set.AsNoTracking().Where(t => t.Type == type), fromTicks, toTicks), categories), accountIds), tags), currencyCodes)
                .GroupBy(t => new { t.CategoryId, t.AccountCurrencyCode })
                .Select(g => new CategorySum(g.Key.CategoryId, g.Key.AccountCurrencyCode, g.Sum(t => t.ConvertedAmount)))
                .ToListAsync();
            return Result<IReadOnlyList<CategorySum>>.Success(sums);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<CategorySum>>.Failure(
                new PersistenceException("Failed to fetch the sums of the transactions.", ex));
        }
    }

    /// <summary>
    /// The sums of the transactions of one type (such as "Expense" or "Income"), one per counterparty (null: no counterparty) and per currency
    /// of the account: the reports by counterparty. Only that type counts (not the others, such as transfers or balance adjustments),
    /// in the currency of the account, whatever the account or the counterparty is. Only the transactions of the period count: from
    /// <paramref name="fromTicks"/> (included) to <paramref name="toTicks"/> (not included), both in UTC ticks, an end that is null being no limit.
    /// Only the transactions of the chosen <paramref name="categories"/> count (see <see cref="TransactionCategoryFilter"/>) and of the chosen
    /// <paramref name="accountIds"/> (hidden and archived accounts too) and with the chosen <paramref name="tags"/> (see
    /// <see cref="TransactionTagFilter"/>) and in the chosen <paramref name="currencyCodes"/> (the currency of the account); null or empty is no filter.
    /// </summary>
    public async Task<Result<IReadOnlyList<CounterpartySum>>> FetchSumsByCounterpartyAsync(
        string type, long? fromTicks = null, long? toTicks = null, TransactionCategoryFilter? categories = null,
        IReadOnlyCollection<Guid>? accountIds = null, TransactionTagFilter? tags = null, IReadOnlyCollection<string>? currencyCodes = null)
    {
        try
        {
            var sums = await InCurrencies(InTags(InAccounts(InCategories(InPeriod(Set.AsNoTracking().Where(t => t.Type == type), fromTicks, toTicks), categories), accountIds), tags), currencyCodes)
                .GroupBy(t => new { t.CounterpartyId, t.AccountCurrencyCode })
                .Select(g => new CounterpartySum(g.Key.CounterpartyId, g.Key.AccountCurrencyCode, g.Sum(t => t.ConvertedAmount)))
                .ToListAsync();
            return Result<IReadOnlyList<CounterpartySum>>.Success(sums);
        }
        catch (Exception ex)
        {
            return Result<IReadOnlyList<CounterpartySum>>.Failure(
                new PersistenceException("Failed to fetch the sums of the transactions.", ex));
        }
    }

    /// <summary>
    /// The transactions that make up one row of a report by category: those of one type (such as "Expense" or "Income") in one currency of
    /// the account (<paramref name="currencyCode"/>, the currency of the card of the report) whose category is the one that <paramref name="row"/>
    /// names (see <see cref="TransactionCategoryFilter"/>: some categories, or with nothing chosen and <c>IncludeNone</c> the transactions without
    /// one). The period and the filters are those of the sums (<see cref="FetchSumsByCategoryAsync"/>), so the total of the row is the amount of the
    /// row in the report. One page, newest first: <paramref name="take"/> transactions after <paramref name="skip"/> of them.
    /// </summary>
    public Task<Result<TransactionsOfRow>> FetchByCategoryRowAsync(
        string type, string currencyCode, TransactionCategoryFilter row, int skip, int take,
        long? fromTicks = null, long? toTicks = null, TransactionCategoryFilter? categories = null,
        IReadOnlyCollection<Guid>? accountIds = null, TransactionTagFilter? tags = null, IReadOnlyCollection<string>? currencyCodes = null) =>
        FetchRowAsync(
            InCategories(InFilters(type, currencyCode, fromTicks, toTicks, categories, accountIds, tags, currencyCodes), row),
            skip, take);

    /// <summary>
    /// The transactions that make up one row of a report by counterparty: those of one type (such as "Expense" or "Income") in one currency of
    /// the account (<paramref name="currencyCode"/>, the currency of the card of the report) whose counterparty is <paramref name="counterpartyId"/>
    /// (null: the transactions without a counterparty). The period and the filters are those of the sums (<see cref="FetchSumsByCounterpartyAsync"/>),
    /// so the total of the row is the amount of the row in the report. One page, newest first: <paramref name="take"/> transactions after
    /// <paramref name="skip"/> of them.
    /// </summary>
    public Task<Result<TransactionsOfRow>> FetchByCounterpartyRowAsync(
        string type, string currencyCode, Guid? counterpartyId, int skip, int take,
        long? fromTicks = null, long? toTicks = null, TransactionCategoryFilter? categories = null,
        IReadOnlyCollection<Guid>? accountIds = null, TransactionTagFilter? tags = null, IReadOnlyCollection<string>? currencyCodes = null)
    {
        var transactions = InFilters(type, currencyCode, fromTicks, toTicks, categories, accountIds, tags, currencyCodes);
        return FetchRowAsync(
            counterpartyId is { } id
                ? transactions.Where(t => t.CounterpartyId == id)
                : transactions.Where(t => t.CounterpartyId == null),
            skip, take);
    }

    /// <summary>The transactions of one type in one currency of the account that the period and the filters let through: what the sums count.</summary>
    private IQueryable<TransactionEntity> InFilters(
        string type, string currencyCode, long? fromTicks, long? toTicks, TransactionCategoryFilter? categories,
        IReadOnlyCollection<Guid>? accountIds, TransactionTagFilter? tags, IReadOnlyCollection<string>? currencyCodes) =>
        InCurrencies(InTags(InAccounts(InCategories(InPeriod(
            Set.AsNoTracking().Where(t => t.Type == type && t.AccountCurrencyCode == currencyCode), fromTicks, toTicks), categories), accountIds), tags), currencyCodes);

    /// <summary>A page of the transactions of a row, newest first (those of the same moment in the order of their ids, so that no page repeats or skips one), and the count and the total of the whole row.</summary>
    private static async Task<Result<TransactionsOfRow>> FetchRowAsync(IQueryable<TransactionEntity> row, int skip, int take)
    {
        try
        {
            var totals = await row
                .GroupBy(_ => 1)
                .Select(g => new { Count = g.Count(), Total = g.Sum(t => t.ConvertedAmount) })
                .FirstOrDefaultAsync();
            if (totals is null)
                return Result<TransactionsOfRow>.Success(new TransactionsOfRow([], 0, 0m));

            var items = await row
                .Include(t => t.Currency)
                .Include(t => t.Category)
                .Include(t => t.TransactionTags)
                .OrderByDescending(t => t.TransactionDateTicks)
                .ThenBy(t => t.Id)
                .Skip(skip)
                .Take(take)
                .ToListAsync();
            return Result<TransactionsOfRow>.Success(new TransactionsOfRow(items, totals.Count, totals.Total));
        }
        catch (Exception ex)
        {
            return Result<TransactionsOfRow>.Failure(
                new PersistenceException("Failed to fetch the transactions of the row of the report.", ex));
        }
    }

    /// <summary>
    /// The moments of the first and the last transaction of one type (such as "Expense" or "Income"), whatever the account is, in UTC ticks;
    /// null when there is no transaction of that type. Only the transactions of the chosen <paramref name="categories"/>,
    /// <paramref name="accountIds"/>, <paramref name="tags"/> and <paramref name="currencyCodes"/> count.
    /// </summary>
    public async Task<Result<TransactionDateRange?>> FetchDateRangeAsync(
        string type, TransactionCategoryFilter? categories = null, IReadOnlyCollection<Guid>? accountIds = null, TransactionTagFilter? tags = null,
        IReadOnlyCollection<string>? currencyCodes = null)
    {
        try
        {
            var range = await InCurrencies(InTags(InAccounts(InCategories(Set.AsNoTracking().Where(t => t.Type == type), categories), accountIds), tags), currencyCodes)
                .GroupBy(_ => 1)
                .Select(g => new TransactionDateRange(g.Min(t => t.TransactionDateTicks), g.Max(t => t.TransactionDateTicks)))
                .FirstOrDefaultAsync();
            return Result<TransactionDateRange?>.Success(range);
        }
        catch (Exception ex)
        {
            return Result<TransactionDateRange?>.Failure(
                new PersistenceException("Failed to fetch the dates of the transactions.", ex));
        }
    }

    /// <summary>
    /// Only the transactions whose own category is one of the chosen ones, and with <c>IncludeNone</c> those without a category;
    /// no filter (or nothing chosen) lets every transaction through.
    /// </summary>
    private static IQueryable<TransactionEntity> InCategories(IQueryable<TransactionEntity> transactions, TransactionCategoryFilter? categories)
    {
        if (categories is null || categories.IsEmpty)
            return transactions;

        var ids = categories.Ids.Select(id => (Guid?)id).ToList();
        return categories.IncludeNone
            ? transactions.Where(t => t.CategoryId == null || ids.Contains(t.CategoryId))
            : transactions.Where(t => ids.Contains(t.CategoryId));
    }

    /// <summary>Only the transactions of the chosen accounts; null or nothing chosen lets every transaction through.</summary>
    private static IQueryable<TransactionEntity> InAccounts(IQueryable<TransactionEntity> transactions, IReadOnlyCollection<Guid>? accountIds)
    {
        if (accountIds is null || accountIds.Count == 0)
            return transactions;

        var ids = accountIds.ToList();
        return transactions.Where(t => ids.Contains(t.AccountId));
    }

    /// <summary>
    /// Only the transactions that have at least one of the chosen tags, or with <c>MatchAll</c> every one of them; null or nothing chosen lets
    /// every transaction through. The tags are looked up for each transaction, never joined, so that a transaction counts once.
    /// </summary>
    private static IQueryable<TransactionEntity> InTags(IQueryable<TransactionEntity> transactions, TransactionTagFilter? tags)
    {
        if (tags is null || tags.IsEmpty)
            return transactions;

        var ids = tags.Ids.Distinct().ToList();
        return tags.MatchAll
            ? transactions.Where(t => t.TransactionTags.Count(x => ids.Contains(x.TagId)) == ids.Count)
            : transactions.Where(t => t.TransactionTags.Any(x => ids.Contains(x.TagId)));
    }

    /// <summary>
    /// Only the transactions of the accounts in the chosen currencies (the currency of the account, not the one the transaction was paid in);
    /// null or nothing chosen lets every transaction through.
    /// </summary>
    private static IQueryable<TransactionEntity> InCurrencies(IQueryable<TransactionEntity> transactions, IReadOnlyCollection<string>? currencyCodes)
    {
        if (currencyCodes is null || currencyCodes.Count == 0)
            return transactions;

        var codes = currencyCodes.ToList();
        return transactions.Where(t => codes.Contains(t.AccountCurrencyCode));
    }

    /// <summary>The transactions dated from <paramref name="fromTicks"/> (included) to <paramref name="toTicks"/> (not included), in UTC ticks; an end that is null is no limit.</summary>
    private static IQueryable<TransactionEntity> InPeriod(IQueryable<TransactionEntity> transactions, long? fromTicks, long? toTicks)
    {
        if (fromTicks is { } from)
            transactions = transactions.Where(t => t.TransactionDateTicks >= from);
        if (toTicks is { } to)
            transactions = transactions.Where(t => t.TransactionDateTicks < to);
        return transactions;
    }
}
