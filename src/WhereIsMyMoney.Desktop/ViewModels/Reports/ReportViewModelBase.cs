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
public abstract partial class ReportViewModelBase : ViewModelBase
{
    private const string LoadFailedMessage = "Failed to load the report. Please try again.";

    /// <summary>The number of the newest request; the answer to an older one is dropped, so a slow answer never replaces a newer one.</summary>
    private int _request;

    public abstract string Title { get; }

    /// <summary>What the report says when there is nothing to report ("No expenses yet.").</summary>
    public abstract string EmptyText { get; }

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

    public async Task LoadAsync()
    {
        var request = ++_request;
        var result  = await FetchAsync();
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
        IsLoaded = true;
        OnPropertyChanged(nameof(IsEmpty));
    }
}
