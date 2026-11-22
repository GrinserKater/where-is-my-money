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

    public Task<Result<IReadOnlyDictionary<Guid, Guid>>> FetchAccountIdsAsync(IReadOnlyCollection<Guid> transactionIds) =>
        repository.FetchAccountIdsAsync(transactionIds);

    public Task<Result<IReadOnlyDictionary<Guid, decimal>>> FetchTransactionSumsByAccountAsync() =>
        repository.FetchTransactionSumsByAccountAsync();

    public async Task<Result> AddAsync(Transaction transaction) =>
        RejectSingleTransferLeg(transaction) ?? ValidateTags(transaction)
        ?? await repository.AddAsync(transaction.ToEntity());

    public async Task<Result> UpdateAsync(Transaction transaction) =>
        RejectSingleTransferLeg(transaction) ?? ValidateTags(transaction)
        ?? await repository.UpdateAsync((transaction with { IsEdited = true, UpdatedAt = DateTimeOffset.UtcNow }).ToEntity());

    private static Result? RejectSingleTransferLeg(Transaction transaction) =>
        transaction.Type == TransactionType.Transfer
            ? Result.Failure(new InvalidOperationException("A transfer must be saved together with its other leg."))
            : null;

    private static Result? ValidateTags(Transaction transaction) =>
        transaction.TagIds.Distinct().Count() > Transaction.MaxTags
            ? Result.Failure(new InvalidOperationException($"A transaction can have at most {Transaction.MaxTags} tags."))
            : null;

    /// <summary>Deletes the transaction; a transfer leg is deleted together with its other leg in one save.</summary>
    public async Task<Result> DeleteAsync(Transaction transaction)
    {
        if (transaction.LinkedTransactionId is { } linkedId)
        {
            var linked = await repository.GetByIdAsync(t => t.Id == linkedId);
            if (!linked.IsSuccess) return Result.Failure(linked.Error!);
            if (linked.Value is not null)
                return await repository.DeleteRangeAsync([transaction.ToEntity(), linked.Value]);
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

    /// <summary>Stores both legs of a transfer (debit on the source, credit on the target) in one save.</summary>
    public async Task<Result> AddTransferAsync(Transaction debit, Transaction credit)
    {
        if (ValidateTransfer(debit, credit) is { } invalid) return invalid;

        return await repository.AddRangeAsync(
        [
            (debit  with { LinkedTransactionId = credit.Id }).ToEntity(),
            (credit with { LinkedTransactionId = debit.Id }).ToEntity(),
        ]);
    }

    /// <summary>Updates both legs of a transfer in one save.</summary>
    public async Task<Result> UpdateTransferAsync(Transaction debit, Transaction credit)
    {
        if (ValidateTransfer(debit, credit) is { } invalid) return invalid;

        var now = DateTimeOffset.UtcNow;
        return await repository.UpdateRangeAsync(
        [
            (debit  with { LinkedTransactionId = credit.Id, IsEdited = true, UpdatedAt = now }).ToEntity(),
            (credit with { LinkedTransactionId = debit.Id,  IsEdited = true, UpdatedAt = now }).ToEntity(),
        ]);
    }

    private static Result? ValidateTransfer(Transaction debit, Transaction credit)
    {
        if (debit.Type != TransactionType.Transfer || credit.Type != TransactionType.Transfer
            || !debit.IsDebit || credit.IsDebit)
            return Invalid("A transfer needs a debit leg and a credit leg of type Transfer.");
        if (debit.Id == credit.Id || debit.AccountId == credit.AccountId)
            return Invalid("A transfer needs two different accounts.");
        if (debit.Amount <= 0 || credit.Amount <= 0 || debit.ConvertedAmount <= 0 || credit.ConvertedAmount <= 0)
            return Invalid("A transfer amount must be positive.");
        if (HasCategorisation(debit) || HasCategorisation(credit))
            return Invalid("A transfer cannot have a category, a payee or payer, or tags.");
        return null;

        static Result Invalid(string message) => Result.Failure(new InvalidOperationException(message));
        static bool HasCategorisation(Transaction t) =>
            t.CategoryId is not null || t.CounterpartyId is not null || t.TagIds.Count > 0;
    }
}
