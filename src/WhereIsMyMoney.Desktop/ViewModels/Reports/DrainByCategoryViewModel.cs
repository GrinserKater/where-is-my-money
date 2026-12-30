using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Drain · By category": the spending by category.</summary>
public class DrainByCategoryViewModel(IReportAgent reportAgent, ReportPeriodSelection? period = null, ReportFilters? filters = null, ReportDisplay? display = null) : CategoryReportViewModelBase(period, filters, display)
{
    public override string Title => "Drain · By category";

    protected override TransactionType RowType => TransactionType.Expense;

    protected override string Counted => "expenses";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchDrainByCategoryAsync(Filter, GroupSubcategories);

    protected override Task<Result<DaySpan?>> FetchDaysAsync() =>
        reportAgent.FetchTransactionDaysAsync(TransactionType.Expense, Filter);
}
