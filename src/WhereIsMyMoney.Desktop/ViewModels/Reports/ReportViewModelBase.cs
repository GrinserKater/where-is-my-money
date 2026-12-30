using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>A row of a tile of a report: one category or counterparty with its amount, as the user reads it.</summary>
/// <param name="row">What the row says.</param>
/// <param name="open">What a click on the row does (it is told the row); a row without it cannot be opened.</param>
public sealed class ReportTileRowViewModel(FacetRow row, Action<FacetRow>? open = null)
{
    public string Name => row.Name;

    /// <summary>Opens the list of the transactions that make up the row (null when the row cannot be opened).</summary>
    public ICommand? OpenCommand { get; } = open is null ? null : new RelayCommand(() => open(row));

    public bool CanOpen => OpenCommand is not null;

    /// <summary>The amount itself, not rounded: the length of the bar of the chart.</summary>
    public double Amount => (double)row.Amount;

    public string AmountDisplay => row.Amount.ToString("N2", CultureInfo.CurrentCulture);

    /// <summary>The share of the total of the currency with one decimal ("66.7%").</summary>
    public string PercentDisplay => (row.Share * 100m).ToString("0.0", CultureInfo.CurrentCulture) + "%";

    /// <summary>The share as a fraction from 0 to 1: the length of the bar.</summary>
    public double Share => (double)row.Share;

    /// <summary>What the chart says at the end of the bar: the amount and the percent ("1,000.00 · 66.7%").</summary>
    public string ChartLabel => $"{AmountDisplay} · {PercentDisplay}";
}

/// <summary>A tile of a report: one currency with its total and its rows.</summary>
public sealed partial class CurrencyTileViewModel : ObservableObject, IDisposable
{
    private readonly CurrencyFacet _facet;
    private readonly string        _barColor;

    /// <param name="open">What a click on a row does (it is told the row); a card without it has rows that cannot be opened.</param>
    public CurrencyTileViewModel(CurrencyFacet facet, ReportDisplay display, string barColor, Action<FacetRow>? open = null)
    {
        _facet    = facet;
        _barColor = barColor;
        Display   = display;
        Rows      = facet.Rows.Select(r => new ReportTileRowViewModel(r, open)).ToList();
        Chart     = display.IsChart ? new TileChart(Rows, barColor) : null;
        display.PropertyChanged += OnDisplayChanged;
    }

    public string CurrencyCode => _facet.CurrencyCode;

    /// <summary>Whether the card shows its rows as a list or as a chart: the choice of the reports.</summary>
    public ReportDisplay Display { get; }

    public string TotalDisplay => _facet.Total.ToString("N2", CultureInfo.CurrentCulture);

    public IReadOnlyList<ReportTileRowViewModel> Rows { get; }

    /// <summary>
    /// The rows as a chart, while the chart is chosen (otherwise null). Every time the chart is chosen it is a new one, so that the chart
    /// control is drawn anew and plays its animation again, and a chart that was shown is never drawn again (the library releases what it drew
    /// with when a chart is closed).
    /// </summary>
    [ObservableProperty]
    public partial TileChart? Chart { get; private set; }

    private void OnDisplayChanged(object? sender, PropertyChangedEventArgs e)
    {
        // one switch tells the card twice (the chart and the list): the card changes once
        if (Display.IsChart == (Chart is not null))
            return;

        Chart = Display.IsChart ? new TileChart(Rows, _barColor) : null;
    }

    /// <summary>The card is replaced or its report is closed: it no longer follows the choice of the reports.</summary>
    public void Dispose()
    {
        Display.PropertyChanged -= OnDisplayChanged;
        Chart = null;
    }
}

/// <summary>What the reports have in common: the period and the filters, the days of "All time", a load that can fail, an empty state.</summary>
public abstract partial class ReportViewModelBase : ViewModelBase, IDisposable
{
    private const string LoadFailedMessage = "Failed to load the report. Please try again.";

    /// <summary>The number of the newest request; the answer to an older one is dropped, so a slow answer never replaces a newer one.</summary>
    private int _request;

    /// <summary>The days of the first and the last transaction that the report counts, read with the last load when the period has no limit.</summary>
    private DaySpan? _days;

    /// <param name="period">The period that the reports count, shared by all of them; a report without one has its own, the current month.</param>
    /// <param name="filters">The filters of the reports, shared by all of them; a report without them has its own, with nothing chosen.</param>
    /// <param name="display">How the reports show their figures, shared by all of them; a report without it has its own, showing the list.</param>
    protected ReportViewModelBase(ReportPeriodSelection? period, ReportFilters? filters, ReportDisplay? display)
    {
        Period  = period ?? new ReportPeriodSelection();
        Filters = filters ?? new ReportFilters();
        Display = display ?? new ReportDisplay();
        Period.PeriodChanged   += OnPeriodChanged;
        Filters.FiltersChanged += OnFiltersChanged;
    }

    public abstract string Title { get; }

    /// <summary>What the report counts, as the empty report names it ("expenses", "income").</summary>
    protected abstract string Counted { get; }

    /// <summary>How the empty report says that the filters match nothing: "No expenses match the filters." or "No income matches the filters.".</summary>
    protected virtual string Matching => "match";

    /// <summary>
    /// What the report says when there is nothing to report ("No expenses in this period.", with no period "No expenses yet.", with a filter
    /// "No expenses match the filters.").
    /// </summary>
    public string EmptyText =>
        Filters.IsActive ? $"No {Counted} {Matching} the filters."
        : Period.IsAllTime ? $"No {Counted} yet."
        : $"No {Counted} in this period.";

    /// <summary>The period that the report counts.</summary>
    public ReportPeriodSelection Period { get; }

    /// <summary>The filters that narrow what the report counts.</summary>
    public ReportFilters Filters { get; }

    /// <summary>Whether the report shows its figures as a list or as a chart.</summary>
    public ReportDisplay Display { get; }

    /// <summary>
    /// What the report says about the days that it counts: the period, and when it has no limit also the days of the first and the last
    /// transaction ("All time (25 Jan 2015 – 31 Dec 2029)").
    /// </summary>
    public string PeriodText => _days is { } days
        ? $"{Period.Description} ({DescribeDays(days)})"
        : Period.Description;

    private static string DescribeDays(DaySpan days) => days.First == days.Last
        ? ReportPeriodSelection.FormatDay(days.First)
        : $"{ReportPeriodSelection.FormatDay(days.First)} – {ReportPeriodSelection.FormatDay(days.Last)}";

    /// <summary>What the report asks the agent for.</summary>
    protected ReportFilter Filter => new(Period.Period, Filters.ChosenCategories, Filters.ChosenAccounts, Filters.ChosenTags, Filters.ChosenCurrencies);

    /// <summary>The last reload that a change started (to wait for it).</summary>
    public Task ReloadTask { get; protected set; } = Task.CompletedTask;

    /// <summary>Whether the first answer has come: before it nothing is said about an empty report.</summary>
    [ObservableProperty]
    public partial bool IsLoaded { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>There is nothing to report yet. The view is told when a load has changed it.</summary>
    public abstract bool IsEmpty { get; }

    /// <summary>Asks the agent for the days of the first and the last transaction of the type that this report counts.</summary>
    protected abstract Task<Result<DaySpan?>> FetchDaysAsync();

    private void OnPeriodChanged(object? sender, EventArgs e) => Reload();

    private void OnFiltersChanged(object? sender, EventArgs e) => Reload();

    /// <summary>What the report counts has changed: it counts again.</summary>
    private void Reload()
    {
        _days = null;   // they belong to what was counted
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(PeriodText));
        ReloadTask = LoadAsync();
    }

    /// <summary>The report is closed: it no longer follows the period and the filters.</summary>
    public virtual void Dispose()
    {
        Period.PeriodChanged   -= OnPeriodChanged;
        Filters.FiltersChanged -= OnFiltersChanged;
    }

    /// <summary>Reads the report again and shows it.</summary>
    public abstract Task LoadAsync();

    /// <summary>
    /// Asks <paramref name="fetch"/> for the data of the report and shows it with <paramref name="show"/> (an empty list when it fails, with
    /// the error said); an answer to a request that a newer one has replaced is dropped.
    /// </summary>
    protected async Task LoadAsync<TFacet>(Func<Task<Result<IReadOnlyList<TFacet>>>> fetch, Action<IReadOnlyList<TFacet>> show)
    {
        var request = ++_request;
        var result  = await fetch();

        // the days are a note on the report, not the report: when they cannot be read, the report goes without them
        DaySpan? days = null;
        if (request == _request && result.IsSuccess && Period.IsAllTime)
        {
            var span = await FetchDaysAsync();
            days = span.IsSuccess ? span.Value : null;
        }

        if (request != _request)
            return;

        show(result.IsSuccess ? result.Value! : []);
        Error    = result.IsSuccess ? null : LoadFailedMessage;
        _days    = days;
        IsLoaded = true;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(PeriodText));
    }
}
