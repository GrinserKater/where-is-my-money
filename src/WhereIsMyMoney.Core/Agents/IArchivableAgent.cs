using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface IArchivableAgent<TModel>
{
    Task<Result<IReadOnlyList<TModel>>>          FetchAllAsync();
    Task<Result<int>>                            CountTransactionsAsync(Guid id);
    Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync();
    Task<Result>                                 AddAsync(TModel item);
    Task<Result>                                 UpdateAsync(TModel item);
    Task<Result>                                 DeleteAsync(TModel item);
    Task<Result>                                 ArchiveAsync(TModel item);
    Task<Result>                                 UnarchiveAsync(TModel item);
}
