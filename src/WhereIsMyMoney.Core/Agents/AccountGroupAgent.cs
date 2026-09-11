using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class AccountGroupAgent(AccountGroupRepository repository) : IAccountGroupAgent
{
    public async Task<Result<IReadOnlyList<AccountGroup>>> FetchAllAsync()
    {
        var result = await repository.FetchAllAsync();
        if (!result.IsSuccess)
            return Result<IReadOnlyList<AccountGroup>>.Failure(result.Error!);

        return Result<IReadOnlyList<AccountGroup>>.Success(
            result.Value!.Select(e => e.ToModel()).ToList());
    }

    public Task<Result> AddAsync(AccountGroup group) =>
        repository.AddAsync(group.ToEntity());

    public Task<Result> UpdateAsync(AccountGroup group) =>
        repository.UpdateAsync(group.ToEntity());

    public Task<Result> DeleteAsync(AccountGroup group) =>
        repository.DeleteAsync(group.ToEntity());
}
