using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface IAccountAgent
{
    Task<Result<IReadOnlyList<Account>>> FetchAllAccountsAsync();
    Task<Result<Account?>> FetchAccountByIdAsync(Guid id);
    Task<Result> AddAccountAsync(Account account);
    Task<Result> UpdateAccountAsync(Account account);

    /// <summary>What deleting the account would delete besides the account itself; a failure when there is no such account.</summary>
    Task<Result<AccountDeletionInfo>> DescribeDeletionAsync(Guid accountId);

    /// <summary>
    /// Deletes the account with its transactions and the other legs of its transfers (the legs in other accounts), in one
    /// save: all or nothing. The balances of those other accounts change.
    /// </summary>
    Task<Result> DeleteAccountAsync(Account account);
    Task<Result> ReorderAccountsAsync(IReadOnlyList<Account> accounts);
}
