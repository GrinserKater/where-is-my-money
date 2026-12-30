using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Gain · By category": the income by category.</summary>
public class GainByCategoryViewModel(IReportAgent reportAgent, ReportPeriodSelection? period = null, ReportFilters? filters = null, ReportDisplay? display = null) : CategoryReportViewModelBase(period, filters, display)
{
    public override string Title => "Gain · By category";

    protected override TransactionType RowType => TransactionType.Income;

    protected override string Counted => "income";

    protected override string BarColor => TileChart.GainColor;

    protected override string Matching => "matches";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchGainByCategoryAsync(Filter, GroupSubcategories);

    protected override Task<Result<DaySpan?>> FetchDaysAsync() =>
        reportAgent.FetchTransactionDaysAsync(TransactionType.Income, Filter);
}
