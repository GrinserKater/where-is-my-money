using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Globalization;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Search;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class TransactionListViewModel : ViewModelBase
{
    private readonly Guid                   _accountId;
    private readonly decimal                _initialBalance;
    private readonly ITransactionAgent      _transactionAgent;
    private readonly ICurrencyAgent         _currencyAgent;
    private readonly ICategoryAgent?        _categoryAgent;
    private readonly ICounterpartyAgent?    _counterpartyAgent;
    private readonly ITagAgent?             _tagAgent;
    private readonly Action<ViewModelBase?> _showOverlay;
    private readonly Func<decimal, Task>?   _onDataChanged;
    private readonly Func<Guid, string?>?   _accountNameOf;
    private readonly Func<IReadOnlyList<AccountPickerItem>>? _accountsProvider;

    /// <summary>The last deleted transaction (for undo); a transfer is remembered with both of its legs.</summary>
    private sealed record DeletedTransaction(Transaction First, Transaction? OtherLeg);

    private DeletedTransaction? _deleted;

    private async Task NotifyDataChangedAsync()
    {
        if (_onDataChanged is not null)
            await _onDataChanged(Balance);
    }

    public string AccountName  { get; }
    public string CurrencyCode { get; }
    public bool   IsArchived   { get; }
    public bool   IsReadOnly   => IsArchived;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BalanceDisplay))]
    public partial decimal Balance { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotEmpty))]
    [NotifyPropertyChangedFor(nameof(ShowResultCount))]
    public partial bool IsEmpty { get; set; } = true;

    public bool   IsNotEmpty     => !IsEmpty;
    public string BalanceDisplay => $"{Balance:N2} {CurrencyCode}";

    [ObservableProperty]
    public partial bool IsEditingBalance { get; set; }

    [ObservableProperty]
    public partial string PendingBalanceText { get; set; } = string.Empty;

    /// <summary>The rows shown: the transactions of the account that match the search and the filters.</summary>
    public BulkObservableCollection<TransactionRowViewModel> Transactions { get; } = [];

    private readonly List<TransactionRowViewModel> _allRows = [];
    private bool    _applyingFilter;

    // ── Search and filters ──────────────────────────────────────────────────────

    [ObservableProperty] public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty] public partial bool FilterIncome            { get; set; }
    [ObservableProperty] public partial bool FilterExpense           { get; set; }
    [ObservableProperty] public partial bool FilterTransfer          { get; set; }
    [ObservableProperty] public partial bool FilterBalanceAdjustment { get; set; }

    [ObservableProperty] public partial DateTime? FromDate    { get; set; }
    [ObservableProperty] public partial bool      FromHasTime { get; set; }
    [ObservableProperty] public partial int       FromHour    { get; set; }
    [ObservableProperty] public partial int       FromMinute  { get; set; }

    [ObservableProperty] public partial DateTime? ToDate      { get; set; }
    [ObservableProperty] public partial bool      ToHasTime   { get; set; }
    [ObservableProperty] public partial int       ToHour      { get; set; }
    [ObservableProperty] public partial int       ToMinute    { get; set; }

    [ObservableProperty] public partial bool IsFilterPanelOpen { get; set; }

    /// <summary>Whether a search or a filter is in effect.</summary>
    public bool IsFiltering => BuildFilter().IsActive;

    /// <summary>The number of filters in effect (the types count as one, each date as one); shown on the filter button.</summary>
    public int ActiveFilterCount =>
        (BuildTypes().Count > 0 ? 1 : 0) + (FromDate is not null ? 1 : 0) + (ToDate is not null ? 1 : 0);

    public bool HasActiveFilters => ActiveFilterCount > 0;

    /// <summary>"12 of 230" while a search or a filter is in effect.</summary>
    /// <summary>The "x of y" count is shown while something is filtered, and only when the account has transactions.</summary>
    public bool ShowResultCount => IsFiltering && IsNotEmpty;

    public string ResultCountText => $"{Transactions.Count} of {_allRows.Count}";

    /// <summary>Transactions exist, but none of them matches the search and the filters.</summary>
    public bool ShowNoMatches => IsFiltering && _allRows.Count > 0 && Transactions.Count == 0;

    /// <summary>Tells what the date fields stand for: the whole day, an exact moment, or the resolved range.</summary>
    public string? DateRangeHint =>
        (FromDate, ToDate) switch
        {
            (null, null)     => null,
            ({ }, { })       => DescribeRange(),
            ({ }, null)      => FromHasTime ? "Exact date and time" : "Whole day",
            _                => ToHasTime   ? "Exact date and time" : "Whole day",
        };

    private string DescribeRange()
    {
        var (start, end) = TransactionFilter.Resolve(
            BuildBound(FromDate, FromHasTime, FromHour, FromMinute),
            BuildBound(ToDate, ToHasTime, ToHour, ToMinute));
        return $"{start:dd.MM.yyyy HH:mm} – {end:dd.MM.yyyy HH:mm}";
    }

    private HashSet<TransactionType> BuildTypes()
    {
        var types = new HashSet<TransactionType>();
        if (FilterIncome)            types.Add(TransactionType.Income);
        if (FilterExpense)           types.Add(TransactionType.Expense);
        if (FilterTransfer)          types.Add(TransactionType.Transfer);
        if (FilterBalanceAdjustment) types.Add(TransactionType.BalanceAdjustment);
        return types;
    }

    private DateBound? BuildBound(DateTime? date, bool hasTime, int hour, int minute) =>
        date is { } d ? new DateBound(d, hasTime ? new TimeOnly(Math.Clamp(hour, 0, 23), Math.Clamp(minute, 0, 59)) : null) : null;

    private TransactionFilter BuildFilter() => new(
        SearchQuery.Parse(SearchText),
        BuildTypes(),
        BuildBound(FromDate, FromHasTime, FromHour, FromMinute),
        BuildBound(ToDate, ToHasTime, ToHour, ToMinute));

    partial void OnSearchTextChanged(string value)               => ApplyFilter();
    partial void OnFilterIncomeChanged(bool value)               => ApplyFilter();
    partial void OnFilterExpenseChanged(bool value)              => ApplyFilter();
    partial void OnFilterTransferChanged(bool value)             => ApplyFilter();
    partial void OnFilterBalanceAdjustmentChanged(bool value)    => ApplyFilter();
    partial void OnFromDateChanged(DateTime? value)              => ApplyFilter();
    partial void OnFromHasTimeChanged(bool value)                => ApplyFilter();
    partial void OnFromHourChanged(int value)                    => ApplyFilter();
    partial void OnFromMinuteChanged(int value)                  => ApplyFilter();
    partial void OnToDateChanged(DateTime? value)                => ApplyFilter();
    partial void OnToHasTimeChanged(bool value)                  => ApplyFilter();
    partial void OnToHourChanged(int value)                      => ApplyFilter();
    partial void OnToMinuteChanged(int value)                    => ApplyFilter();

    [RelayCommand]
    private void ToggleFilterPanel() => IsFilterPanelOpen = !IsFilterPanelOpen;

    /// <summary>Clears the search and every filter.</summary>
    [RelayCommand]
    private void ClearFilters() => ResetFilters();

    /// <summary>The search and the filters as they are now, to be carried over to the list of another account.</summary>
    public TransactionFilterState CaptureFilterState() => new(
        SearchText, FilterIncome, FilterExpense, FilterTransfer, FilterBalanceAdjustment,
        FromDate, FromHasTime, FromHour, FromMinute, ToDate, ToHasTime, ToHour, ToMinute, IsFilterPanelOpen);

    /// <summary>Takes over the search and the filters of another account's list.</summary>
    public void RestoreFilterState(TransactionFilterState state)
    {
        _applyingFilter = true;
        try
        {
            SearchText = state.SearchText;
            FilterIncome = state.Income; FilterExpense = state.Expense;
            FilterTransfer = state.Transfer; FilterBalanceAdjustment = state.BalanceAdjustment;
            FromDate = state.FromDate; FromHasTime = state.FromHasTime; FromHour = state.FromHour; FromMinute = state.FromMinute;
            ToDate   = state.ToDate;   ToHasTime   = state.ToHasTime;   ToHour   = state.ToHour;   ToMinute   = state.ToMinute;
            IsFilterPanelOpen = state.IsFilterPanelOpen;
        }
        finally
        {
            _applyingFilter = false;
        }
        ApplyFilter();
    }

    private void ResetFilters()
    {
        _applyingFilter = true;
        try
        {
            SearchText = string.Empty;
            FilterIncome = FilterExpense = FilterTransfer = FilterBalanceAdjustment = false;
            FromDate = null; FromHasTime = false; FromHour = 0; FromMinute = 0;
            ToDate   = null; ToHasTime   = false; ToHour   = 0; ToMinute   = 0;
        }
        finally
        {
            _applyingFilter = false;
        }
        ApplyFilter();
    }

    /// <summary>
    /// Shows the rows that match the search and the filters, marking what was searched for. After a (re)load every row is a new
    /// one, so <paramref name="replaceAll"/> replaces them in one step; a change of the search or the filters keeps the rows that stay.
    /// </summary>
    private void ApplyFilter(bool replaceAll = false)
    {
        if (_applyingFilter) return;

        var filter  = BuildFilter();
        var visible = _allRows.Where(r => filter.Matches(r.OriginalTransaction, r.SearchData)).ToList();

        foreach (var row in visible)
            row.ApplyHighlight(filter.Query, TransactionSearch.MatchesAmount(row.SearchData, filter.Query));

        if (replaceAll)
        {
            Transactions.ReplaceAll(visible);
        }
        else
        {
            // Keep the rows that stay (in their order), remove the others and insert the new ones.
            var keep = visible.ToHashSet();
            for (var i = Transactions.Count - 1; i >= 0; i--)
                if (!keep.Contains(Transactions[i]))
                    Transactions.RemoveAt(i);
            for (var i = 0; i < visible.Count; i++)
                if (i >= Transactions.Count || !ReferenceEquals(Transactions[i], visible[i]))
                    Transactions.Insert(i, visible[i]);
        }

        OnPropertyChanged(nameof(IsFiltering));
        OnPropertyChanged(nameof(ActiveFilterCount));
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(ResultCountText));
        OnPropertyChanged(nameof(ShowResultCount));
        OnPropertyChanged(nameof(ShowNoMatches));
        OnPropertyChanged(nameof(DateRangeHint));
    }

    public TransactionListViewModel(
        Guid accountId, string accountName, string currencyCode,
        decimal initialBalance, bool isArchived,
        ITransactionAgent transactionAgent, ICurrencyAgent currencyAgent,
        Action<ViewModelBase?> showOverlay,
        Func<decimal, Task>? onDataChanged = null,
        ICategoryAgent? categoryAgent = null,
        ICounterpartyAgent? counterpartyAgent = null,
        ITagAgent? tagAgent = null,
        Func<Guid, string?>? accountNameOf = null,
        Func<IReadOnlyList<AccountPickerItem>>? accountsProvider = null)
    {
        _accountId        = accountId;
        _initialBalance   = initialBalance;
        _transactionAgent = transactionAgent;
        _currencyAgent    = currencyAgent;
        _categoryAgent    = categoryAgent;
        _counterpartyAgent = counterpartyAgent;
        _tagAgent          = tagAgent;
        _showOverlay      = showOverlay;
        _onDataChanged    = onDataChanged;
        _accountNameOf    = accountNameOf;
        _accountsProvider = accountsProvider;
        AccountName       = accountName;
        CurrencyCode      = currencyCode;
        IsArchived        = isArchived;
        Balance           = initialBalance;
    }

    public async Task LoadAsync()
    {
        var result = await _transactionAgent.FetchByAccountAsync(_accountId);
        if (!result.IsSuccess) return;

        var transactions = result.Value!;

        var counterpartNames = await FetchTransferCounterpartNamesAsync(transactions);
        var categoryPaths    = await FetchCategoryPathsAsync(transactions);
        var counterpartyNames = await FetchCounterpartyNamesAsync(transactions);
        var tagNames          = await FetchTagNamesAsync(transactions);

        _allRows.Clear();
        foreach (var tx in transactions)
        {
            var counterpartName = tx.LinkedTransactionId is { } linkedId
                ? counterpartNames.GetValueOrDefault(linkedId)
                : null;
            var categoryPath = tx.CategoryId is { } categoryId
                ? categoryPaths.GetValueOrDefault(categoryId) ?? tx.Category?.Name
                : null;
            var counterpartyName = tx.CounterpartyId is { } counterpartyId
                ? counterpartyNames.GetValueOrDefault(counterpartyId)
                : null;
            var rowTagNames = tx.TagIds
                .Select(id => tagNames.GetValueOrDefault(id))
                .Where(n => n is not null)
                .Select(n => n!)
                .ToList();
            var row = new TransactionRowViewModel(tx, CurrencyCode, counterpartName, categoryPath, counterpartyName, rowTagNames);
            if (!IsArchived)
            {
                if (tx.Type != TransactionType.BalanceAdjustment)
                    row.EditCommand = new RelayCommand(() => RequestEditTransactionCommand.Execute(row));
                row.DeleteCommand = new RelayCommand(() => RequestDeleteTransactionCommand.Execute(row));
            }
            _allRows.Add(row);
        }

        Balance = _initialBalance + transactions.Sum(tx => tx.IsDebit ? -tx.ConvertedAmount : tx.ConvertedAmount);
        IsEmpty = _allRows.Count == 0;

        ApplyFilter(replaceAll: true);
    }

    /// <summary>
    /// Reloads after a transaction was added or the dialog was closed. The search and the filters start over only when a new
    /// transaction appeared (so not after editing, and not after cancelling the dialog).
    /// </summary>
    private async Task LoadAfterAddAsync()
    {
        var known = _allRows.Select(r => r.Id).ToHashSet();
        await LoadAsync();
        if (_allRows.Any(r => !known.Contains(r.Id)))
            ResetFilters();
    }

    /// <summary>The tags used by the transactions (id → name), for the search.</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> FetchTagNamesAsync(IReadOnlyList<Transaction> transactions)
    {
        if (_tagAgent is null || transactions.All(t => t.TagIds.Count == 0))
            return new Dictionary<Guid, string>();

        var all = await _tagAgent.FetchAllAsync();
        return all.IsSuccess
            ? all.Value!.ToDictionary(t => t.Id, t => t.Name)
            : new Dictionary<Guid, string>();
    }

    /// <summary>The categories used by the transactions as shown on a row (id → "Parent › Child").</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> FetchCategoryPathsAsync(IReadOnlyList<Transaction> transactions)
    {
        if (_categoryAgent is null || transactions.All(t => t.CategoryId is null))
            return new Dictionary<Guid, string>();

        var all = await _categoryAgent.FetchAllAsync();
        if (!all.IsSuccess) return new Dictionary<Guid, string>();

        var names = all.Value!.ToDictionary(c => c.Id, c => c.Name);
        return all.Value!.ToDictionary(
            c => c.Id,
            c => TransactionRowContent.CategoryPath(
                c.Name, c.ParentId is { } parentId ? names.GetValueOrDefault(parentId) : null));
    }

    /// <summary>The counterparties used by the transactions (id → name).</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> FetchCounterpartyNamesAsync(IReadOnlyList<Transaction> transactions)
    {
        if (_counterpartyAgent is null || transactions.All(t => t.CounterpartyId is null))
            return new Dictionary<Guid, string>();

        var all = await _counterpartyAgent.FetchAllAsync();
        return all.IsSuccess
            ? all.Value!.ToDictionary(c => c.Id, c => c.Name)
            : new Dictionary<Guid, string>();
    }

    /// <summary>Names of the accounts on the other side of the transfers in the list (transaction id of the other leg → name).</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> FetchTransferCounterpartNamesAsync(IReadOnlyList<Transaction> transactions)
    {
        var otherLegIds = transactions
            .Where(t => t.Type == TransactionType.Transfer && t.LinkedTransactionId.HasValue)
            .Select(t => t.LinkedTransactionId!.Value)
            .Distinct()
            .ToList();
        if (otherLegIds.Count == 0 || _accountNameOf is null) return new Dictionary<Guid, string>();

        var accounts = await _transactionAgent.FetchAccountIdsAsync(otherLegIds);
        if (!accounts.IsSuccess) return new Dictionary<Guid, string>();

        var names = new Dictionary<Guid, string>();
        foreach (var (legId, accountId) in accounts.Value!)
            if (_accountNameOf(accountId) is { } name)
                names[legId] = name;
        return names;
    }

    [RelayCommand]
    private async Task OpenAddTransaction()
    {
        AddEditTransactionViewModel? vm = null;
        vm = new AddEditTransactionViewModel(
            _accountId, CurrencyCode, () => CloseTransactionWindow(vm!.IsSaved),
            _transactionAgent, _currencyAgent,
            categoryAgent: _categoryAgent,
            counterpartyAgent: _counterpartyAgent,
            tagAgent: _tagAgent,
            accountsProvider: _accountsProvider);
        _showOverlay(vm);
        await vm.LoadAsync();
    }

    [RelayCommand]
    private async Task RequestEditTransaction(TransactionRowViewModel row)
    {
        // A transfer is edited as a whole, so the dialog gets both of its legs.
        Transaction? otherLeg = null;
        if (row.OriginalTransaction.Type == TransactionType.Transfer)
        {
            if (row.OriginalTransaction.LinkedTransactionId is not { } otherId) return;
            var other = await _transactionAgent.FetchByIdAsync(otherId);
            if (!other.IsSuccess || other.Value is null) return;
            otherLeg = other.Value;
        }

        AddEditTransactionViewModel? vm = null;
        vm = new AddEditTransactionViewModel(
            _accountId, CurrencyCode, () => CloseTransactionWindow(vm!.IsSaved),
            _transactionAgent, _currencyAgent,
            categoryAgent: _categoryAgent,
            counterpartyAgent: _counterpartyAgent,
            tagAgent: _tagAgent,
            editTransaction: row.OriginalTransaction,
            accountsProvider: _accountsProvider,
            editOtherLeg: otherLeg);
        _showOverlay(vm);
        await vm.LoadAsync();
    }

    [RelayCommand]
    private void RequestDeleteTransaction(TransactionRowViewModel row)
    {
        var vm = new ConfirmDeleteTransactionViewModel(
            row.AmountDisplay, row.DateDisplay,
            onConfirm: () =>
            {
                _showOverlay(null);
                _ = DeleteTransactionAsync(row);
            },
            onCancel: () => _showOverlay(null),
            isTransfer: row.IsTransfer,
            otherAccountName: row.CounterpartAccountName);
        _showOverlay(vm);
    }

    private async Task DeleteTransactionAsync(TransactionRowViewModel row)
    {
        var transaction = row.OriginalTransaction;

        // A transfer is deleted with its other leg, so both are remembered for undo.
        Transaction? otherLeg = null;
        if (transaction.Type == TransactionType.Transfer && transaction.LinkedTransactionId is { } otherId)
        {
            var other = await _transactionAgent.FetchByIdAsync(otherId);
            if (other.IsSuccess) otherLeg = other.Value;
        }

        var result = await _transactionAgent.DeleteAsync(transaction);
        if (!result.IsSuccess) return;
        _deleted = new DeletedTransaction(transaction, otherLeg);
        await LoadAsync();
        await NotifyDataChangedAsync();
    }

    [RelayCommand]
    private async Task UndoDelete()
    {
        if (_deleted is null) return;
        var toRestore = _deleted;
        _deleted      = null;

        var result = toRestore.OtherLeg is { } otherLeg
            ? await RestoreTransferAsync(toRestore.First, otherLeg)
            : await _transactionAgent.AddAsync(toRestore.First);
        if (!result.IsSuccess)
        {
            _deleted = toRestore;
            return;
        }
        await LoadAsync();
        await NotifyDataChangedAsync();
    }

    private Task<Result> RestoreTransferAsync(Transaction one, Transaction other)
    {
        var (debit, credit) = one.IsDebit ? (one, other) : (other, one);
        return _transactionAgent.AddTransferAsync(debit, credit);
    }

    /// <summary>Closes the window of a transaction; only a saved transaction makes the list and the balances load again.</summary>
    private void CloseTransactionWindow(bool saved)
    {
        _showOverlay(null);
        if (saved)
            _ = ReloadAfterSaveAsync();
    }

    /// <summary>
    /// Reloads after an import has added transactions: the search and the filters start over, as after adding a
    /// transaction by hand, and the balances are brought up to date.
    /// </summary>
    public async Task ReloadAfterImportAsync()
    {
        await LoadAfterAddAsync();
        await NotifyDataChangedAsync();
    }

    private async Task ReloadAfterSaveAsync()
    {
        await LoadAfterAddAsync();
        await NotifyDataChangedAsync();
    }

    [RelayCommand]
    private void BeginEditBalance()
    {
        PendingBalanceText = Balance.ToString("F2", CultureInfo.InvariantCulture);
        IsEditingBalance   = true;
    }

    [RelayCommand]
    private void CancelEditBalance() => IsEditingBalance = false;

    [RelayCommand]
    private async Task ConfirmEditBalance()
    {
        IsEditingBalance = false;

        if (!decimal.TryParse(PendingBalanceText, NumberStyles.Any, CultureInfo.InvariantCulture, out var newBalance) &&
            !decimal.TryParse(PendingBalanceText, NumberStyles.Any, CultureInfo.CurrentCulture,    out newBalance))
            return;

        var delta = newBalance - Balance;
        if (delta == 0) return;

        var tx = new Transaction
        {
            Id                  = Guid.CreateVersion7(),
            AccountId           = _accountId,
            Type                = TransactionType.BalanceAdjustment,
            Amount              = Math.Abs(delta),
            ConvertedAmount     = Math.Abs(delta),
            Currency            = new Currency { Code = CurrencyCode, Name = CurrencyCode },
            AccountCurrencyCode = CurrencyCode,
            ExchangeRate        = 1m,
            IsDebit             = delta < 0,
            TransactionDate     = DateTimeOffset.UtcNow,
            CreatedAt           = DateTimeOffset.UtcNow,
            UpdatedAt           = DateTimeOffset.UtcNow,
        };

        var result = await _transactionAgent.AddAsync(tx);
        if (!result.IsSuccess) return;

        await LoadAfterAddAsync();
        await NotifyDataChangedAsync();
    }
}
