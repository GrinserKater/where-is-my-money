using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Drain · By place": the spending at each counterparty.</summary>
public class DrainByPlaceViewModel(IReportAgent reportAgent, ReportPeriodSelection? period = null, ReportFilters? filters = null) : CurrencyReportViewModelBase(period, filters)
{
    public override string Title => "Drain · By place";

    protected override string Counted => "expenses";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchDrainByCounterpartyAsync(Filter);

    protected override Task<Result<DaySpan?>> FetchDaysAsync() =>
        reportAgent.FetchTransactionDaysAsync(TransactionType.Expense, Filter);
}
