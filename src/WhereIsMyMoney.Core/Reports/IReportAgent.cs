using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Reports;

public interface IReportAgent
{
    /// <summary>
    /// The spending by category: one entry per currency of the accounts, the currency with the largest total first.
    /// With <paramref name="groupSubcategories"/> the spending of a subcategory counts in its category of the top level.
    /// </summary>
    Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCategoryAsync(bool groupSubcategories);

    /// <summary>
    /// The income by category: one entry per currency of the accounts, the currency with the largest total first.
    /// The income without a category is one row, "No category".
    /// With <paramref name="groupSubcategories"/> the income of a subcategory counts in its category of the top level.
    /// </summary>
    Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCategoryAsync(bool groupSubcategories);

    /// <summary>
    /// The spending by counterparty: one entry per currency of the accounts, the currency with the largest total first.
    /// The spending without a counterparty is one row, "No payee".
    /// </summary>
    Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCounterpartyAsync();

    /// <summary>
    /// The income by counterparty: one entry per currency of the accounts, the currency with the largest total first.
    /// The income without a counterparty is one row, "No payer".
    /// </summary>
    Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCounterpartyAsync();
}
