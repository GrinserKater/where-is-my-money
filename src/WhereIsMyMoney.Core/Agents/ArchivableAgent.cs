using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

/// <summary>
/// Shared behaviour of agents whose items are never lost once used by transactions: removing an item that is
/// still referenced archives it, removing an unused one deletes it. Derived agents add their own rules
/// through the Validate… and HasOtherReferencesAsync hooks.
/// </summary>
public abstract class ArchivableAgent<TModel, TEntity>(Repository<TEntity> repository)
    : IArchivableAgent<TModel> where TEntity : class
{
    protected abstract TModel ToModel(TEntity entity);
    protected abstract TEntity ToEntity(TModel model);
    protected abstract Guid IdOf(TModel model);
    protected abstract TModel WithArchived(TModel model, bool isArchived);

    public abstract Task<Result<int>> CountTransactionsAsync(Guid id);
    public abstract Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync();

    protected virtual Task<Result> ValidateDeleteAsync(TModel model) => Task.FromResult(Result.Success());
    protected virtual Task<Result> ValidateArchiveAsync(TModel model) => Task.FromResult(Result.Success());
    protected virtual Task<Result> ValidateUnarchiveAsync(TModel model) => Task.FromResult(Result.Success());

    protected virtual Task<Result<bool>> HasOtherReferencesAsync(TModel model) =>
        Task.FromResult(Result<bool>.Success(false));

    public async Task<Result<IReadOnlyList<TModel>>> FetchAllAsync()
    {
        var result = await repository.FetchAllAsync();
        if (!result.IsSuccess)
            return Result<IReadOnlyList<TModel>>.Failure(result.Error!);
        return Result<IReadOnlyList<TModel>>.Success(result.Value!.Select(ToModel).ToList());
    }

    public virtual Task<Result> AddAsync(TModel item) =>
        repository.AddAsync(ToEntity(item));

    public virtual Task<Result> UpdateAsync(TModel item) =>
        repository.UpdateAsync(ToEntity(item));

    public async Task<Result> DeleteAsync(TModel item)
    {
        var validation = await ValidateDeleteAsync(item);
        if (!validation.IsSuccess) return validation;

        var otherReferences = await HasOtherReferencesAsync(item);
        if (!otherReferences.IsSuccess) return Result.Failure(otherReferences.Error!);

        var transactionCount = await CountTransactionsAsync(IdOf(item));
        if (!transactionCount.IsSuccess) return Result.Failure(transactionCount.Error!);

        return otherReferences.Value || transactionCount.Value > 0
            ? await repository.UpdateAsync(ToEntity(WithArchived(item, true)))
            : await repository.DeleteAsync(ToEntity(item));
    }

    public async Task<Result> ArchiveAsync(TModel item)
    {
        var validation = await ValidateArchiveAsync(item);
        if (!validation.IsSuccess) return validation;

        return await repository.UpdateAsync(ToEntity(WithArchived(item, true)));
    }

    public async Task<Result> UnarchiveAsync(TModel item)
    {
        var validation = await ValidateUnarchiveAsync(item);
        if (!validation.IsSuccess) return validation;

        return await repository.UpdateAsync(ToEntity(WithArchived(item, false)));
    }
}
