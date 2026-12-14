using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>A row of the report: what was spent on one category, as the user reads it.</summary>
public sealed class SpendingRowViewModel(SpendingRow row)
{
    public string Name => row.Name;

    public string AmountDisplay => row.Amount.ToString("N2", CultureInfo.CurrentCulture);

    /// <summary>The share of the total of the currency with one decimal ("66.7%").</summary>
    public string PercentDisplay => (row.Share * 100m).ToString("0.0", CultureInfo.CurrentCulture) + "%";

    /// <summary>The share as a fraction from 0 to 1: the length of the bar.</summary>
    public double Share => (double)row.Share;
}

/// <summary>The spending in one currency: a card of the report with its total and its rows.</summary>
public sealed class CurrencySpendingViewModel(CurrencySpending spending)
{
    public string CurrencyCode => spending.CurrencyCode;

    public string TotalDisplay => spending.Total.ToString("N2", CultureInfo.CurrentCulture);

    public IReadOnlyList<SpendingRowViewModel> Rows { get; } = spending.Rows.Select(r => new SpendingRowViewModel(r)).ToList();
}

/// <summary>The report "Drain · By category": the spending by category, a card per currency (the currencies are never converted).</summary>
public partial class ReportsViewModel(IReportAgent reportAgent) : ViewModelBase
{
    private const string LoadFailedMessage = "Failed to load the report. Please try again.";

    /// <summary>The number of the newest request; the answer to an older one is dropped, so a slow answer never replaces a newer one.</summary>
    private int _request;

    public string Title => "Drain · By category";

    public ObservableCollection<CurrencySpendingViewModel> Currencies { get; } = [];

    /// <summary>Counts the spending of a subcategory in its category of the top level; the report is read again when it changes.</summary>
    [ObservableProperty]
    public partial bool GroupSubcategories { get; set; }

    /// <summary>The reload that the checkbox started (to wait for it).</summary>
    public Task ReloadTask { get; private set; } = Task.CompletedTask;

    partial void OnGroupSubcategoriesChanged(bool value) => ReloadTask = LoadAsync();

    /// <summary>Whether the first answer has come: before it nothing is said about an empty report.</summary>
    [ObservableProperty]
    public partial bool IsLoaded { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>There is nothing to report: no expenses yet. The view is told when a load has changed it.</summary>
    public bool IsEmpty => IsLoaded && Error is null && Currencies.Count == 0;

    public async Task LoadAsync()
    {
        var request = ++_request;
        var result  = await reportAgent.FetchSpendingByCategoryAsync(GroupSubcategories);
        if (request != _request)
            return;

        Currencies.Clear();
        if (result.IsSuccess)
        {
            foreach (var spending in result.Value!)
                Currencies.Add(new CurrencySpendingViewModel(spending));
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
