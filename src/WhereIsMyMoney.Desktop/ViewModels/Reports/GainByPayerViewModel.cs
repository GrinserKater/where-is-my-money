using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Gain · By payer": the income from each counterparty.</summary>
public class GainByPayerViewModel(IReportAgent reportAgent) : ReportViewModelBase
{
    public override string Title => "Gain · By payer";

    public override string EmptyText => "No income yet.";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchGainByCounterpartyAsync(ReportFilter.AllTime);
}
