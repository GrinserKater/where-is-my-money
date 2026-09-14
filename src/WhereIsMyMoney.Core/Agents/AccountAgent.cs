using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class AccountAgent(AccountRepository repository) : IAccountAgent
{
    public async Task<Result<IReadOnlyList<Account>>> FetchAllAccountsAsync()
    {
        var result = await repository.FetchAllWithDetailsAsync();
        if (!result.IsSuccess)
            return Result<IReadOnlyList<Account>>.Failure(result.Error!);

        return Result<IReadOnlyList<Account>>.Success(
            result.Value!.Select(e => e.ToModel()).ToList());
    }

    public async Task<Result<Account?>> FetchAccountByIdAsync(Guid id)
    {
        var result = await repository.FetchByIdWithDetailsAsync(id);
        if (!result.IsSuccess)
            return Result<Account?>.Failure(result.Error!);

        return Result<Account?>.Success(result.Value?.ToModel());
    }

    public async Task<Result> AddAccountAsync(Account account) =>
        await repository.AddAsync(account.ToEntity());

    public async Task<Result> UpdateAccountAsync(Account account) =>
        await repository.UpdateAsync(account.ToEntity());

    public async Task<Result> DeleteAccountAsync(Account account) =>
        await repository.DeleteAsync(account.ToEntity());

    public async Task<Result> ReorderAccountsAsync(IReadOnlyList<Account> accounts) =>
        await repository.UpdateRangeAsync(accounts.Select(a => a.ToEntity()));
}
