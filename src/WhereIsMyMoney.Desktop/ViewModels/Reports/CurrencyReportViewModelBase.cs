using System.Collections.ObjectModel;
using WhereIsMyMoney.Core.Models;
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

    /// <summary>The type of the transactions that the report counts: expenses or income.</summary>
    protected abstract TransactionType RowType { get; }

    /// <summary>What the rows of the report are: counterparties, unless the report says otherwise.</summary>
    protected virtual ReportRowKind RowKind => ReportRowKind.Counterparty;

    /// <summary>Whether the report counts the subcategories in their category of the top level (what only the reports by category do).</summary>
    protected virtual bool RowsGrouped => false;

    /// <summary>
    /// What a click on a row does: the main window opens the list of the transactions of the row (it sets this when it opens the report);
    /// while it is not set, the rows cannot be opened.
    /// </summary>
    public Action<ReportRowRequest>? RowOpener { get; set; }

    public override Task LoadAsync() => LoadAsync(FetchAsync, facets =>
    {
        ReleaseCards();
        foreach (var facet in facets)
            Currencies.Add(new CurrencyTileViewModel(facet, Display, BarColor, row => OpenRow(facet.CurrencyCode, row)));
    });

    /// <summary>A row was clicked: asks for the list of its transactions, as the report counts them now.</summary>
    private void OpenRow(string currencyCode, FacetRow row) =>
        RowOpener?.Invoke(new ReportRowRequest(Title, PeriodText, Filter, RowType, RowKind, currencyCode, row.Id, row.Name, RowsGrouped));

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
