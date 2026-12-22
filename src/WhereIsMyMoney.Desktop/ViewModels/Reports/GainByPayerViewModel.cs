using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Gain · By payer": the income from each counterparty.</summary>
public class GainByPayerViewModel(IReportAgent reportAgent, ReportPeriodSelection? period = null, ReportFilters? filters = null) : CurrencyReportViewModelBase(period, filters)
{
    public override string Title => "Gain · By payer";

    protected override string Counted => "income";

    protected override string Matching => "matches";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchGainByCounterpartyAsync(Filter);

    protected override Task<Result<DaySpan?>> FetchDaysAsync() =>
        reportAgent.FetchTransactionDaysAsync(TransactionType.Income, Filter);
}
