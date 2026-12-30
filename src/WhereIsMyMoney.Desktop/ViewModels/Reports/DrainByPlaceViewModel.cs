using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Drain · By place": the spending at each counterparty.</summary>
public class DrainByPlaceViewModel(IReportAgent reportAgent, ReportPeriodSelection? period = null, ReportFilters? filters = null, ReportDisplay? display = null) : CurrencyReportViewModelBase(period, filters, display)
{
    public override string Title => "Drain · By place";

    protected override TransactionType RowType => TransactionType.Expense;

    protected override string Counted => "expenses";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchDrainByCounterpartyAsync(Filter);

    protected override Task<Result<DaySpan?>> FetchDaysAsync() =>
        reportAgent.FetchTransactionDaysAsync(TransactionType.Expense, Filter);
}
