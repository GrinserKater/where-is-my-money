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

    public async Task<Result<AccountDeletionInfo>> DescribeDeletionAsync(Guid accountId)
    {
        var result = await repository.FetchDeletionImpactAsync(accountId);
        if (!result.IsSuccess)
            return Result<AccountDeletionInfo>.Failure(result.Error!);
        if (result.Value is not { } impact)
            return Result<AccountDeletionInfo>.Failure(new InvalidOperationException("The account was not found."));

        return Result<AccountDeletionInfo>.Success(new AccountDeletionInfo(
            impact.TransactionCount,
            impact.OtherLegs
                .OrderBy(l => l.AccountName, StringComparer.OrdinalIgnoreCase)
                .Select(l => new AccountLegCount(l.AccountId, l.AccountName, l.Legs))
                .ToList()));
    }

    public async Task<Result> DeleteAccountAsync(Account account) =>
        await repository.DeleteWithTransferPartnersAsync(account.ToEntity());

    public async Task<Result> ReorderAccountsAsync(IReadOnlyList<Account> accounts) =>
        await repository.UpdateRangeAsync(accounts.Select(a => a.ToEntity()));
}
