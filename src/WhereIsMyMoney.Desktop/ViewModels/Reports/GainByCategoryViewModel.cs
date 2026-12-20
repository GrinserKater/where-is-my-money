using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Gain · By category": the income by category.</summary>
public class GainByCategoryViewModel(IReportAgent reportAgent) : CategoryReportViewModelBase
{
    public override string Title => "Gain · By category";

    public override string EmptyText => "No income yet.";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchGainByCategoryAsync(ReportFilter.AllTime, GroupSubcategories);
}
