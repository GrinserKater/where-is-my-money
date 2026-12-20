using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Reports;

/// <summary>
/// The reports. Each counts only what the <see cref="ReportFilter"/> lets through: the transactions of its period, that is whole days
/// of the local time zone, both ends included.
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
    /// The days of the first and the last transaction of one type (in the local time zone), which is what a report counts when its period has
    /// no limit; null when there is no transaction of that type.
    /// </summary>
    Task<Result<DaySpan?>> FetchTransactionDaysAsync(TransactionType type);
}
