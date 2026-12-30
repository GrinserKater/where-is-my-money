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
    /// The transactions that make up one row of a report by category (<see cref="FetchDrainByCategoryAsync"/> for <see cref="TransactionType.Expense"/>,
    /// <see cref="FetchGainByCategoryAsync"/> for <see cref="TransactionType.Income"/>): those of the <paramref name="filter"/> in the currency of the
    /// card (<paramref name="currencyCode"/>) whose category is <paramref name="categoryId"/>, the row's own id (null: the row without a category).
    /// With <paramref name="groupSubcategories"/> (as the report was made) the subcategories of the category count in it. One page, newest first:
    /// <paramref name="take"/> transactions after <paramref name="skip"/> of them; the count and the total are those of the whole row, so the total
    /// is the amount of the row in the report. A category that does not exist has no transactions.
    /// </summary>
    Task<Result<ReportRowTransactions>> FetchCategoryRowTransactionsAsync(
        ReportFilter filter, TransactionType type, string currencyCode, Guid? categoryId, bool groupSubcategories, int skip, int take);

    /// <summary>
    /// The transactions that make up one row of a report by counterparty (<see cref="FetchDrainByCounterpartyAsync"/> for
    /// <see cref="TransactionType.Expense"/>, <see cref="FetchGainByCounterpartyAsync"/> for <see cref="TransactionType.Income"/>): those of the
    /// <paramref name="filter"/> in the currency of the card (<paramref name="currencyCode"/>) whose counterparty is <paramref name="counterpartyId"/>,
    /// the row's own id (null: the row without a counterparty). One page, newest first: <paramref name="take"/> transactions after
    /// <paramref name="skip"/> of them; the count and the total are those of the whole row, so the total is the amount of the row in the report.
    /// </summary>
    Task<Result<ReportRowTransactions>> FetchCounterpartyRowTransactionsAsync(
        ReportFilter filter, TransactionType type, string currencyCode, Guid? counterpartyId, int skip, int take);

    /// <summary>
    /// The money spent (expenses) and the money received (income) in the period: one entry per currency of the accounts, the currency
    /// with the largest total of both first; a currency with neither is left out. The totals are those of the reports by category.
    /// </summary>
    Task<Result<IReadOnlyList<BalanceFacet>>> FetchDrainVsGainAsync(ReportFilter filter);

    /// <summary>
    /// The days of the first and the last transaction, expenses and income together (in the local time zone), among those that the
    /// <paramref name="filter"/> lets through whatever its period is: what the report "Drain vs Gain" with no period says about itself;
    /// null when there is none.
    /// </summary>
    Task<Result<DaySpan?>> FetchDrainVsGainDaysAsync(ReportFilter filter);

    /// <summary>
    /// The days of the first and the last transaction of one type (in the local time zone) among those that the categories of the
    /// <paramref name="filter"/> let through, whatever its period is: what a report with no period says about itself; null when there is none.
    /// </summary>
    Task<Result<DaySpan?>> FetchTransactionDaysAsync(TransactionType type, ReportFilter filter);
}
