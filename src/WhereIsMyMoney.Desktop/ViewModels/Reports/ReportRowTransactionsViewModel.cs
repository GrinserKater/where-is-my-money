using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>
/// The list of the transactions that make up one row of a report (opened by a click on the row): the transactions come in pages, newest
/// first, and the header says how many there are and what they add up to, which is the amount of the row.
/// </summary>
public sealed partial class ReportRowTransactionsViewModel : ViewModelBase
{
    /// <summary>How many transactions one request brings: the first page and every "Show more".</summary>
    public const int PageSize = 100;

    private const string LoadFailedMessage = "Failed to load the transactions. Please try again.";

    private readonly ReportRowRequest       _request;
    private readonly IReportAgent           _reportAgent;
    private readonly ICategoryAgent         _categoryAgent;
    private readonly ICounterpartyAgent     _counterpartyAgent;
    private readonly ITagAgent              _tagAgent;
    private readonly Func<Guid, string?>    _accountNameOf;
    private readonly Action                 _onClose;

    /// <summary>The names that the rows show, read once with the first page (a name that cannot be read is left out, as in the list of an account).</summary>
    private IReadOnlyDictionary<Guid, string> _categoryPaths     = new Dictionary<Guid, string>();
    private IReadOnlyDictionary<Guid, string> _counterpartyNames = new Dictionary<Guid, string>();
    private IReadOnlyDictionary<Guid, string> _tagNames          = new Dictionary<Guid, string>();

    private bool _namesRead;

    public ReportRowTransactionsViewModel(
        ReportRowRequest request, IReportAgent reportAgent, ICategoryAgent categoryAgent, ICounterpartyAgent counterpartyAgent,
        ITagAgent tagAgent, Func<Guid, string?> accountNameOf, Action onClose)
    {
        _request           = request;
        _reportAgent       = reportAgent;
        _categoryAgent     = categoryAgent;
        _counterpartyAgent = counterpartyAgent;
        _tagAgent          = tagAgent;
        _accountNameOf     = accountNameOf;
        _onClose           = onClose;
    }

    /// <summary>The name of the row, as the report shows it.</summary>
    public string Title => _request.Name;

    /// <summary>Where the list comes from: the report and the days that it counts ("Drain · By category · This month").</summary>
    public string Subtitle => $"{_request.ReportTitle} · {_request.PeriodText}";

    /// <summary>The transactions shown so far, newest first.</summary>
    public ObservableCollection<TransactionRowViewModel> Rows { get; } = [];

    /// <summary>How many transactions make up the row (all of them, not only the ones shown).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyPropertyChangedFor(nameof(HasMore))]
    public partial int Count { get; private set; }

    /// <summary>What the transactions add up to, in the currency of the card: the amount of the row.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    public partial decimal Total { get; private set; }

    /// <summary>A page is being read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanShowMore))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoading { get; private set; }

    /// <summary>The first answer has come: before it nothing is said about an empty list.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoaded { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial string? Error { get; private set; }

    /// <summary>"3 transactions · 138.00 CHF" (the header is empty until the first answer, and when there is none).</summary>
    public string Summary => !IsLoaded || (Error is not null && Count == 0)
        ? string.Empty
        : $"{Count} {(Count == 1 ? "transaction" : "transactions")} · {Total.ToString("N2", CultureInfo.CurrentCulture)} {_request.CurrencyCode}";

    /// <summary>There are transactions of the row that are not shown yet.</summary>
    public bool HasMore => Rows.Count < Count;

    public bool CanShowMore => HasMore && !IsLoading;

    /// <summary>The row has no transactions (it had some when the report counted them, and does not any more).</summary>
    public bool IsEmpty => IsLoaded && !IsLoading && Error is null && Rows.Count == 0;

    /// <summary>Reads the first page.</summary>
    public async Task LoadAsync()
    {
        await EnsureNamesAsync();
        await LoadPageAsync();
    }

    [RelayCommand(CanExecute = nameof(CanShowMore))]
    private Task ShowMore() => LoadPageAsync();

    [RelayCommand]
    private void Close() => _onClose();

    private async Task LoadPageAsync()
    {
        if (IsLoading)
            return;

        IsLoading = true;
        ShowMoreCommand.NotifyCanExecuteChanged();
        try
        {
            var result = await FetchPageAsync(Rows.Count);
            if (!result.IsSuccess)
            {
                Error = LoadFailedMessage;
                return;
            }

            Error = null;
            var page = result.Value!;
            foreach (var tx in page.Items)
                Rows.Add(RowOf(tx));

            Count = page.Count;
            Total = page.Total;
        }
        finally
        {
            IsLoaded  = true;
            IsLoading = false;
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(HasMore));
            OnPropertyChanged(nameof(CanShowMore));
            OnPropertyChanged(nameof(IsEmpty));
            ShowMoreCommand.NotifyCanExecuteChanged();
        }
    }

    private Task<Result<ReportRowTransactions>> FetchPageAsync(int skip) => _request.Kind == ReportRowKind.Category
        ? _reportAgent.FetchCategoryRowTransactionsAsync(
            _request.Filter, _request.Type, _request.CurrencyCode, _request.Id, _request.GroupSubcategories, skip, PageSize)
        : _reportAgent.FetchCounterpartyRowTransactionsAsync(
            _request.Filter, _request.Type, _request.CurrencyCode, _request.Id, skip, PageSize);

    private TransactionRowViewModel RowOf(Transaction tx)
    {
        var categoryPath = tx.CategoryId is { } categoryId
            ? _categoryPaths.GetValueOrDefault(categoryId) ?? tx.Category?.Name
            : null;
        var counterpartyName = tx.CounterpartyId is { } counterpartyId
            ? _counterpartyNames.GetValueOrDefault(counterpartyId)
            : null;
        var tagNames = tx.TagIds
            .Select(id => _tagNames.GetValueOrDefault(id))
            .Where(n => n is not null)
            .Select(n => n!)
            .ToList();

        // no buttons to edit or delete: the list only shows what the row counts
        return new TransactionRowViewModel(
            tx, _request.CurrencyCode, counterpartAccountName: null, categoryPath, counterpartyName, tagNames, _accountNameOf(tx.AccountId));
    }

    private async Task EnsureNamesAsync()
    {
        if (_namesRead)
            return;

        _namesRead = true;

        var categories = await _categoryAgent.FetchAllAsync();
        if (categories.IsSuccess)
        {
            var names = categories.Value!.ToDictionary(c => c.Id, c => c.Name);
            _categoryPaths = categories.Value!.ToDictionary(
                c => c.Id,
                c => TransactionRowContent.CategoryPath(c.Name, c.ParentId is { } parentId ? names.GetValueOrDefault(parentId) : null));
        }

        var counterparties = await _counterpartyAgent.FetchAllAsync();
        if (counterparties.IsSuccess)
            _counterpartyNames = counterparties.Value!.ToDictionary(c => c.Id, c => c.Name);

        var tags = await _tagAgent.FetchAllAsync();
        if (tags.IsSuccess)
            _tagNames = tags.Value!.ToDictionary(t => t.Id, t => t.Name);
    }
}
