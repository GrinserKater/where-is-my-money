using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class TransactionAgent(TransactionRepository repository) : ITransactionAgent
{
    public async Task<Result<IReadOnlyList<Transaction>>> FetchByAccountAsync(Guid accountId)
    {
        var result = await repository.FetchByAccountAsync(accountId);
        if (!result.IsSuccess)
            return Result<IReadOnlyList<Transaction>>.Failure(result.Error!);
        return Result<IReadOnlyList<Transaction>>.Success(
            result.Value!.Select(e => e.ToModel()).ToList());
    }

    public async Task<Result<IReadOnlyList<Transaction>>> FetchPagedByAccountAsync(
        Guid accountId, int skip, int take)
    {
        var result = await repository.FetchPagedByAccountAsync(accountId, skip, take);
        if (!result.IsSuccess)
            return Result<IReadOnlyList<Transaction>>.Failure(result.Error!);
        return Result<IReadOnlyList<Transaction>>.Success(
            result.Value!.Select(e => e.ToModel()).ToList());
    }

    public async Task<Result<Transaction?>> FetchByIdAsync(Guid id)
    {
        var result = await repository.FetchByIdWithCurrencyAsync(id);
        if (!result.IsSuccess)
            return Result<Transaction?>.Failure(result.Error!);
        return Result<Transaction?>.Success(result.Value?.ToModel());
    }

    public Task<Result<IReadOnlyDictionary<Guid, decimal>>> FetchTransactionSumsByAccountAsync() =>
        repository.FetchTransactionSumsByAccountAsync();

    public async Task<Result> AddAsync(Transaction transaction) =>
        ValidateTags(transaction) ?? await repository.AddAsync(transaction.ToEntity());

    public async Task<Result> UpdateAsync(Transaction transaction) =>
        ValidateTags(transaction)
        ?? await repository.UpdateAsync((transaction with { IsEdited = true, UpdatedAt = DateTimeOffset.UtcNow }).ToEntity());

    private static Result? ValidateTags(Transaction transaction) =>
        transaction.TagIds.Distinct().Count() > Transaction.MaxTags
            ? Result.Failure(new InvalidOperationException($"A transaction can have at most {Transaction.MaxTags} tags."))
            : null;

    public async Task<Result> DeleteAsync(Transaction transaction)
    {
        if (transaction.LinkedTransactionId.HasValue)
        {
            var linked = await repository.GetByIdAsync(
                t => t.Id == transaction.LinkedTransactionId.Value);
            if (linked.IsSuccess && linked.Value is not null)
            {
                var deleteLinked = await repository.DeleteAsync(linked.Value);
                if (!deleteLinked.IsSuccess) return deleteLinked;
            }
        }
        return await repository.DeleteAsync(transaction.ToEntity());
    }

    public Task<Result<int>> CountByCategoryAsync(Guid categoryId) =>
        repository.CountByCategoryAsync(categoryId);

    public Task<Result<int>> CountByCounterpartyAsync(Guid counterpartyId) =>
        repository.CountByCounterpartyAsync(counterpartyId);

    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCounterpartyAsync() =>
        repository.FetchCountsByCounterpartyAsync();

    public Task<Result<int>> CountByTagAsync(Guid tagId) =>
        repository.CountByTagAsync(tagId);

    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByTagAsync() =>
        repository.FetchCountsByTagAsync();

    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCategoryAsync() =>
        repository.FetchCountsByCategoryAsync();

    public async Task<Result> AddTransferAsync(Transaction debit, Transaction credit)
    {
        var addDebit = await repository.AddAsync(debit.ToEntity());
        if (!addDebit.IsSuccess) return addDebit;
        return await repository.AddAsync(credit.ToEntity());
    }
}
