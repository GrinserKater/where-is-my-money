using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>The report "Drain · By place": the spending at each counterparty.</summary>
public class DrainByPlaceViewModel(IReportAgent reportAgent) : SpendingReportViewModel
{
    public override string Title => "Drain · By place";

    protected override Task<Result<IReadOnlyList<CurrencySpending>>> FetchAsync() =>
        reportAgent.FetchSpendingByCounterpartyAsync();
}
