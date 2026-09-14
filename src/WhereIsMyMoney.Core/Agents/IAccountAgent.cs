using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface IAccountAgent
{
    Task<Result<IReadOnlyList<Account>>> FetchAllAccountsAsync();
    Task<Result<Account?>> FetchAccountByIdAsync(Guid id);
    Task<Result> AddAccountAsync(Account account);
    Task<Result> UpdateAccountAsync(Account account);
    Task<Result> DeleteAccountAsync(Account account);
    Task<Result> ReorderAccountsAsync(IReadOnlyList<Account> accounts);
}
