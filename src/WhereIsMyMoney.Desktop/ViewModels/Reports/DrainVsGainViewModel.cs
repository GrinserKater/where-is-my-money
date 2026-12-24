using System.Collections.ObjectModel;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The report "Drain vs Gain": per currency the money spent, the money received and the difference.</summary>
public class DrainVsGainViewModel(IReportAgent reportAgent, ReportPeriodSelection? period = null, ReportFilters? filters = null, ReportDisplay? display = null) : ReportViewModelBase(period, filters, display)
{
    public override string Title => "Drain vs Gain";

    protected override string Counted => "expenses or income";

    /// <summary>A card per currency (the currencies are never converted).</summary>
    public ObservableCollection<BalanceTileViewModel> Balances { get; } = [];

    public override bool IsEmpty => IsLoaded && Error is null && Balances.Count == 0;

    public override Task LoadAsync() => LoadAsync(() => reportAgent.FetchDrainVsGainAsync(Filter), cards =>
    {
        Balances.Clear();
        foreach (var card in cards)
            Balances.Add(new BalanceTileViewModel(card));
    });

    protected override Task<Result<DaySpan?>> FetchDaysAsync() => reportAgent.FetchDrainVsGainDaysAsync(Filter);
}
