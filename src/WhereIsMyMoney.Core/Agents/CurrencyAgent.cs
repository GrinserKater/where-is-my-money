using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public class CurrencyAgent(CurrencyRepository repository) : ICurrencyAgent
{
    public async Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync()
    {
        var result = await repository.FetchAllAsync();
        if (!result.IsSuccess)
            return Result<IReadOnlyList<Currency>>.Failure(result.Error!);

        return Result<IReadOnlyList<Currency>>.Success(
            result.Value!.OrderBy(e => e.Name).Select(e => e.ToModel()).ToList());
    }
}
