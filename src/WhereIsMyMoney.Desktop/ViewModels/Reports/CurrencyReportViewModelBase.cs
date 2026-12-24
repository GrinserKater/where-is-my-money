using System.Collections.ObjectModel;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>What the reports that list rows per currency have in common: a tile per currency (the currencies are never converted).</summary>
public abstract class CurrencyReportViewModelBase(ReportPeriodSelection? period, ReportFilters? filters, ReportDisplay? display) : ReportViewModelBase(period, filters, display)
{
    public ObservableCollection<CurrencyTileViewModel> Currencies { get; } = [];

    /// <summary>There is nothing to report yet. The view is told when a load has changed it.</summary>
    public override bool IsEmpty => IsLoaded && Error is null && Currencies.Count == 0;

    /// <summary>The colour of the bars of the chart: red for the spending, green for the income.</summary>
    protected virtual string BarColor => TileChart.DrainColor;

    /// <summary>Asks the agent for the data of this report.</summary>
    protected abstract Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync();

    public override Task LoadAsync() => LoadAsync(FetchAsync, facets =>
    {
        ReleaseCards();
        foreach (var facet in facets)
            Currencies.Add(new CurrencyTileViewModel(facet, Display, BarColor));
    });

    /// <summary>The report is closed: its cards no longer follow the choice of the reports.</summary>
    public override void Dispose()
    {
        ReleaseCards();
        base.Dispose();
    }

    private void ReleaseCards()
    {
        foreach (var card in Currencies)
            card.Dispose();
        Currencies.Clear();
    }
}
