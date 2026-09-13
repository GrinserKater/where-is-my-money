using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface ICurrencyAgent
{
    Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync();
}
