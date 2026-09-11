using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface IAccountGroupAgent
{
    Task<Result<IReadOnlyList<AccountGroup>>> FetchAllAsync();
    Task<Result> AddAsync(AccountGroup group);
    Task<Result> UpdateAsync(AccountGroup group);
    Task<Result> DeleteAsync(AccountGroup group);
}
