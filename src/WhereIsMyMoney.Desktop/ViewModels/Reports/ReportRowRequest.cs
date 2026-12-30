using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>What a row of a report is made of: a category (with its subcategories, when they are grouped) or a counterparty.</summary>
public enum ReportRowKind
{
    Category,
    Counterparty,
}

/// <summary>
/// What the user clicked in a report: the row with everything that is needed to list the transactions that make it up, the way the report
/// counted them.
/// </summary>
/// <param name="ReportTitle">The title of the report ("Drain · By category").</param>
/// <param name="PeriodText">What the report says about the days that it counts ("This month").</param>
/// <param name="Filter">What the report counted: the period and the filters, as they were when the row was clicked.</param>
/// <param name="Type">The type of the transactions that the report counts: expenses or income.</param>
/// <param name="Kind">Whether the row is a category or a counterparty.</param>
/// <param name="CurrencyCode">The currency of the card that the row is on.</param>
/// <param name="Id">The category or the counterparty of the row; null for the row of the transactions without one.</param>
/// <param name="Name">The name of the row as the report shows it.</param>
/// <param name="GroupSubcategories">Whether the report counts the subcategories in their category of the top level (for a category row).</param>
public sealed record ReportRowRequest(
    string ReportTitle,
    string PeriodText,
    ReportFilter Filter,
    TransactionType Type,
    ReportRowKind Kind,
    string CurrencyCode,
    Guid? Id,
    string Name,
    bool GroupSubcategories);
