using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Drain · By category": the spending by category.</summary>
public class DrainByCategoryViewModel(IReportAgent reportAgent) : CategoryReportViewModelBase
{
    public override string Title => "Drain · By category";

    public override string EmptyText => "No expenses yet.";

    protected override Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync() =>
        reportAgent.FetchDrainByCategoryAsync(ReportFilter.AllTime, GroupSubcategories);
}
