using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Gain · By payer": the income from each counterparty.</summary>
public class GainByPayerViewModel(IReportAgent reportAgent, ReportPeriodSelection? period = null, ReportFilters? filters = null, ReportDisplay? display = null) : CurrencyReportViewModelBase(period, filters, display)
{
    public override string Title => "Gain · By payer";

    protected override TransactionType RowType => TransactionType.Income;

    protected override string Counted => "income";

    protected override string BarColor => TileChart.GainColor;

    protected override string Matching => "matches";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchGainByCounterpartyAsync(Filter);

    protected override Task<Result<DaySpan?>> FetchDaysAsync() =>
        reportAgent.FetchTransactionDaysAsync(TransactionType.Income, Filter);
}
