using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface ICategoryAgent
{
    Task<Result<IReadOnlyList<Category>>> FetchAllAsync();
    Task<Result<int>>                     CountTransactionsAsync(Guid categoryId);
    Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync();
    Task<Result>                          AddAsync(Category category);
    Task<Result>                          UpdateAsync(Category category);
    Task<Result>                          DeleteAsync(Category category);
    Task<Result>                          ArchiveAsync(Category category);
    Task<Result>                          UnarchiveAsync(Category category);
}
