using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Reports;

/// <summary>
/// The reports. Each counts only what the <see cref="ReportFilter"/> lets through: the transactions of its period, that is whole days
/// of the local time zone, both ends included, and of the categories that it lets through.
/// </summary>
public interface IReportAgent
{
    /// <summary>
    /// The spending by category: one entry per currency of the accounts, the currency with the largest total first.
    /// With <paramref name="groupSubcategories"/> the spending of a subcategory counts in its category of the top level.
    /// </summary>
    Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCategoryAsync(ReportFilter filter, bool groupSubcategories);

    /// <summary>
    /// The income by category: one entry per currency of the accounts, the currency with the largest total first.
    /// The income without a category is one row, "No category".
    /// With <paramref name="groupSubcategories"/> the income of a subcategory counts in its category of the top level.
    /// </summary>
    Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCategoryAsync(ReportFilter filter, bool groupSubcategories);

    /// <summary>
    /// The spending by counterparty: one entry per currency of the accounts, the currency with the largest total first.
    /// The spending without a counterparty is one row, "No payee".
    /// </summary>
    Task<Result<IReadOnlyList<CurrencyFacet>>> FetchDrainByCounterpartyAsync(ReportFilter filter);

    /// <summary>
    /// The income by counterparty: one entry per currency of the accounts, the currency with the largest total first.
    /// The income without a counterparty is one row, "No payer".
    /// </summary>
    Task<Result<IReadOnlyList<CurrencyFacet>>> FetchGainByCounterpartyAsync(ReportFilter filter);

    /// <summary>
    /// The days of the first and the last transaction of one type (in the local time zone) among those that the categories of the
    /// <paramref name="filter"/> let through, whatever its period is: what a report with no period says about itself; null when there is none.
    /// </summary>
    Task<Result<DaySpan?>> FetchTransactionDaysAsync(TransactionType type, ReportFilter filter);
}
