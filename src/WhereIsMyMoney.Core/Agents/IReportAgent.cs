using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface IReportAgent
{
    /// <summary>
    /// The spending by category: one entry per currency of the accounts, the currency with the largest total first.
    /// With <paramref name="groupSubcategories"/> the spending of a subcategory counts in its category of the top level.
    /// </summary>
    Task<Result<IReadOnlyList<CurrencySpending>>> FetchSpendingByCategoryAsync(bool groupSubcategories);
}
