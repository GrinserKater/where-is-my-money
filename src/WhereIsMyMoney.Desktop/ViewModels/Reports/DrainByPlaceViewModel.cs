using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Drain · By place": the spending at each counterparty.</summary>
public class DrainByPlaceViewModel(IReportAgent reportAgent) : ReportViewModelBase
{
    public override string Title => "Drain · By place";

    public override string EmptyText => "No expenses yet.";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchDrainByCounterpartyAsync(ReportFilter.AllTime);
}
