using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>A row of a tile of a report: one category or counterparty with its amount, as the user reads it.</summary>
public sealed class ReportTileRowViewModel(FacetRow row)
{
    public string Name => row.Name;

    public string AmountDisplay => row.Amount.ToString("N2", CultureInfo.CurrentCulture);

    /// <summary>The share of the total of the currency with one decimal ("66.7%").</summary>
    public string PercentDisplay => (row.Share * 100m).ToString("0.0", CultureInfo.CurrentCulture) + "%";

    /// <summary>The share as a fraction from 0 to 1: the length of the bar.</summary>
    public double Share => (double)row.Share;
}

/// <summary>A tile of a report: one currency with its total and its rows.</summary>
public sealed class CurrencyTileViewModel(CurrencyFacet facet)
{
    public string CurrencyCode => facet.CurrencyCode;

    public string TotalDisplay => facet.Total.ToString("N2", CultureInfo.CurrentCulture);

    public IReadOnlyList<ReportTileRowViewModel> Rows { get; } = facet.Rows.Select(r => new ReportTileRowViewModel(r)).ToList();
}

/// <summary>What the reports have in common: a tile per currency (the currencies are never converted), a load that can fail, an empty state.</summary>
public abstract partial class ReportViewModelBase : ViewModelBase, IDisposable
{
    private const string LoadFailedMessage = "Failed to load the report. Please try again.";

    /// <summary>The number of the newest request; the answer to an older one is dropped, so a slow answer never replaces a newer one.</summary>
    private int _request;

    /// <summary>The days of the first and the last transaction that the report counts, read with the last load when the period has no limit.</summary>
    private DaySpan? _days;

    /// <param name="period">The period that the reports count, shared by all of them; a report without one has its own, the current month.</param>
    /// <param name="filters">The filters of the reports, shared by all of them; a report without them has its own, with nothing chosen.</param>
    protected ReportViewModelBase(ReportPeriodSelection? period, ReportFilters? filters)
    {
        Period  = period ?? new ReportPeriodSelection();
        Filters = filters ?? new ReportFilters();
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
    protected ReportFilter Filter => new(Period.Period, Filters.ChosenCategories, Filters.ChosenAccounts, Filters.ChosenTags);

    /// <summary>The last reload that a change started (to wait for it).</summary>
    public Task ReloadTask { get; protected set; } = Task.CompletedTask;

    public ObservableCollection<CurrencyTileViewModel> Currencies { get; } = [];

    /// <summary>Whether the first answer has come: before it nothing is said about an empty report.</summary>
    [ObservableProperty]
    public partial bool IsLoaded { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>There is nothing to report yet. The view is told when a load has changed it.</summary>
    public bool IsEmpty => IsLoaded && Error is null && Currencies.Count == 0;

    /// <summary>Asks the agent for the data of this report.</summary>
    protected abstract Task<Result<IReadOnlyList<CurrencyFacet>>> FetchAsync();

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
    public void Dispose()
    {
        Period.PeriodChanged   -= OnPeriodChanged;
        Filters.FiltersChanged -= OnFiltersChanged;
    }

    public async Task LoadAsync()
    {
        var request = ++_request;
        var result  = await FetchAsync();

        // the days are a note on the report, not the report: when they cannot be read, the report goes without them
        DaySpan? days = null;
        if (request == _request && result.IsSuccess && Period.IsAllTime)
        {
            var span = await FetchDaysAsync();
            days = span.IsSuccess ? span.Value : null;
        }

        if (request != _request)
            return;

        Currencies.Clear();
        if (result.IsSuccess)
        {
            foreach (var facet in result.Value!)
                Currencies.Add(new CurrencyTileViewModel(facet));
            Error = null;
        }
        else
        {
            Error = LoadFailedMessage;
        }
        _days    = days;
        IsLoaded = true;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(PeriodText));
    }
}
