using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface ITransactionAgent
{
    Task<Result<IReadOnlyList<Transaction>>>          FetchByAccountAsync(Guid accountId);
    Task<Result<IReadOnlyList<Transaction>>>          FetchPagedByAccountAsync(Guid accountId, int skip, int take);
    Task<Result<Transaction?>>                        FetchByIdAsync(Guid id);
    Task<Result<IReadOnlyDictionary<Guid, Guid>>>     FetchAccountIdsAsync(IReadOnlyCollection<Guid> transactionIds);
    Task<Result<IReadOnlyDictionary<Guid, decimal>>> FetchTransactionSumsByAccountAsync();
    Task<Result>                                      AddAsync(Transaction transaction);
    Task<Result>                                      UpdateAsync(Transaction transaction);
    Task<Result>                                      DeleteAsync(Transaction transaction);
    Task<Result>                                      AddTransferAsync(Transaction debit, Transaction credit);
    Task<Result>                                      UpdateTransferAsync(Transaction debit, Transaction credit);
    Task<Result<int>>                                 CountByCategoryAsync(Guid categoryId);
    Task<Result<IReadOnlyDictionary<Guid, int>>>      FetchCountsByCategoryAsync();
    Task<Result<int>>                                 CountByCounterpartyAsync(Guid counterpartyId);
    Task<Result<IReadOnlyDictionary<Guid, int>>>      FetchCountsByCounterpartyAsync();
    Task<Result<int>>                                 CountByTagAsync(Guid tagId);
    Task<Result<IReadOnlyDictionary<Guid, int>>>      FetchCountsByTagAsync();
}
