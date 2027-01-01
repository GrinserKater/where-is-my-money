using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The screen of an account: its balance and its transactions, newest first. The transactions come in pages: the first one when the screen
/// opens, and the next ones while the list is scrolled. An archived account is shown for reading only.
/// </summary>
public partial class AccountScreenViewModel : ViewModelBase
{
    /// <summary>How many transactions one request brings.</summary>
    public const int PageSize = 50;

    private const string LoadFailedMessage = "Failed to load the transactions. Please try again.";

    private readonly AccountListItem       _account;
    private readonly ITransactionAgent     _transactionAgent;
    private readonly ICategoryAgent        _categoryAgent;
    private readonly ICounterpartyAgent    _counterpartyAgent;
    private readonly Func<Guid, string?>   _accountNameOf;
    private readonly Action                _onBack;
    private readonly Func<Transaction?, Transaction?, Task>? _openEditor;

    private decimal _balance;

    /// <summary>The balance could not be read after a change, so the next read of the first page reads it again.</summary>
    private bool _balanceStale;

    /// <summary>The names that the rows show, read when a row needs them (a name that cannot be read is left out, as on the desktop).</summary>
    private IReadOnlyDictionary<Guid, string>? _categoryPaths;
    private IReadOnlyDictionary<Guid, string>? _counterpartyNames;

    /// <param name="accountNameOf">The name of an account, for the account on the other side of a transfer.</param>
    /// <param name="onBack">What the arrow of the screen does: leaves the screen.</param>
    /// <param name="openEditor">
    /// Opens the form of a new transaction (null) or of the given one, and for a transfer with its other leg; without it the screen only shows
    /// the transactions.
    /// </param>
    public AccountScreenViewModel(
        AccountListItem account, ITransactionAgent transactionAgent, ICategoryAgent categoryAgent, ICounterpartyAgent counterpartyAgent,
        Func<Guid, string?> accountNameOf, Action onBack, Func<Transaction?, Transaction?, Task>? openEditor = null)
    {
        _onBack            = onBack;
        _openEditor        = openEditor;
        _balance           = account.Balance;
        _account           = account;
        _transactionAgent  = transactionAgent;
        _categoryAgent     = categoryAgent;
        _counterpartyAgent = counterpartyAgent;
        _accountNameOf     = accountNameOf;
    }

    public string Name         => _account.Name;
    public string CurrencyCode => _account.CurrencyCode;
    public string IconText     => _account.IconText;

    /// <summary>The balance with the currency ("1,234.50 CHF"): as the list of accounts had it when the screen was opened, and read again after a change.</summary>
    public string BalanceDisplay => $"{_balance.ToString("N2", CultureInfo.CurrentCulture)} {_account.CurrencyCode}";

    /// <summary>The account is archived: its transactions can only be read.</summary>
    public bool IsReadOnly => _account.IsArchived;

    /// <summary>The transactions shown so far, newest first.</summary>
    public ObservableCollection<TransactionListItem> Items { get; } = [];

    /// <summary>The first page is being read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoading { get; private set; } = true;

    /// <summary>Another page is being read.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadMoreCommand))]
    public partial bool IsLoadingMore { get; private set; }

    /// <summary>The first page could not be read: the screen says so and offers to try again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial string? Error { get; private set; }

    public bool HasError => Error is not null;

    /// <summary>Another page could not be read: the list stays, and a button offers to try again (the list does not try by itself).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMoreError))]
    public partial string? MoreError { get; private set; }

    public bool HasMoreError => MoreError is not null;

    /// <summary>There may be more transactions than the pages that were read.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadMoreCommand))]
    public partial bool HasMore { get; private set; }

    /// <summary>The first page was read and the account has no transactions.</summary>
    public bool IsEmpty => !IsLoading && !HasError && Items.Count == 0;

    /// <summary>The arrow of the screen: back to the list of accounts.</summary>
    [RelayCommand]
    private void Back() => _onBack();

    /// <summary>Reads the first page (and the balance, when it could not be read after a change).</summary>
    [RelayCommand]
    private async Task Load()
    {
        Error     = null;
        MoreError = null;
        IsLoading = true;
        try
        {
            var page = await ReadPageAsync(skip: 0);
            if (page is null || (_balanceStale && !await ReadBalanceAsync()))
            {
                Error = LoadFailedMessage;
                return;
            }

            Items.Clear();
            foreach (var item in page)
                Items.Add(item);
            HasMore = page.Count == PageSize;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
        }
    }

    private bool CanOpenEditor() => !IsReadOnly && _openEditor is not null;

    /// <summary>The "+" of the screen: opens the form of a new transaction (not for an archived account).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenEditor))]
    private Task Add()
    {
        OpenError = null;
        return _openEditor!(null, null);
    }

    /// <summary>Whether a tap on the row opens its form: an income, an expense or a transfer of an account that is not archived (a balance adjustment is not edited).</summary>
    public bool CanOpen(TransactionListItem? row) =>
        CanOpenEditor() && row is not null && TransactionEditorViewModel.CanEdit(row.Transaction);

    /// <summary>Said when the form of a transfer could not be opened, because its other leg could not be read; null otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenError))]
    public partial string? OpenError { get; private set; }

    public bool HasOpenError => OpenError is not null;

    /// <summary>A tap on a row: opens the form of its transaction; a transfer is opened with its other leg, which is read first.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task Open(TransactionListItem row)
    {
        var transaction = row.Transaction;
        Transaction? otherLeg = null;
        if (transaction.Type == TransactionType.Transfer)
        {
            otherLeg = await ReadOtherLegAsync(transaction);
            if (otherLeg is null)
            {
                OpenError = "Failed to open the transfer. Please try again.";
                return;
            }
        }

        OpenError = null;
        await _openEditor!(transaction, otherLeg);
    }

    /// <summary>The other leg of a transfer; null when it cannot be read, is not there, or is not the other leg of this one.</summary>
    private async Task<Transaction?> ReadOtherLegAsync(Transaction leg)
    {
        if (leg.LinkedTransactionId is not { } otherId)
            return null;

        var result = await _transactionAgent.FetchByIdAsync(otherId);
        return result is { IsSuccess: true, Value: { Type: TransactionType.Transfer } other } && other.IsDebit != leg.IsDebit ? other : null;
    }

    /// <summary>
    /// Reads the rows and the balance again after a transaction was added, changed or deleted: at least as many rows as were shown, so the
    /// list stays where it was; the rows that exist are replaced one by one, so that it is not scrolled back to the top. When something cannot
    /// be read the screen says so and offers to try again.
    /// </summary>
    public async Task Refresh()
    {
        OpenError = null;
        var take = Math.Max(PageSize, Items.Count);
        var page = await ReadPageAsync(skip: 0, take);
        if (page is null || !await ReadBalanceAsync())
        {
            Items.Clear();
            HasMore = false;
            Error   = LoadFailedMessage;
            OnPropertyChanged(nameof(IsEmpty));
            return;
        }

        Error     = null;
        MoreError = null;
        for (var i = 0; i < page.Count; i++)
        {
            if (i < Items.Count)
                Items[i] = page[i];
            else
                Items.Add(page[i]);
        }
        while (Items.Count > page.Count)
            Items.RemoveAt(Items.Count - 1);

        HasMore = page.Count == take;
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>Reads the balance: the opening balance and the sum of the transactions; false when it cannot be read.</summary>
    private async Task<bool> ReadBalanceAsync()
    {
        var sums = await _transactionAgent.FetchTransactionSumsByAccountAsync();
        _balanceStale = !sums.IsSuccess;
        if (!sums.IsSuccess)
            return false;

        _balance = _account.Account.InitialBalance + sums.Value!.GetValueOrDefault(_account.Id);
        OnPropertyChanged(nameof(BalanceDisplay));
        return true;
    }

    private bool CanLoadMore() => HasMore && !IsLoading && !IsLoadingMore;

    /// <summary>Reads the next page (while the list is scrolled to its end, and for the button after a failure).</summary>
    [RelayCommand(CanExecute = nameof(CanLoadMore))]
    private async Task LoadMore()
    {
        MoreError     = null;
        IsLoadingMore = true;
        try
        {
            var page = await ReadPageAsync(Items.Count);
            if (page is null)
            {
                MoreError = LoadFailedMessage;
                return;
            }

            foreach (var item in page)
                Items.Add(item);
            HasMore = page.Count == PageSize;
        }
        finally
        {
            IsLoadingMore = false;
        }
    }

    /// <summary>
    /// Asks for the next page when the list is near its end, unless the last try failed (then the button is there to try again);
    /// the view calls it while the list is scrolled.
    /// </summary>
    public void LoadMoreIfNeeded()
    {
        if (MoreError is null && LoadMoreCommand.CanExecute(null))
            LoadMoreCommand.Execute(null);
    }

    /// <summary>The rows of one page; null when the page cannot be read.</summary>
    private async Task<IReadOnlyList<TransactionListItem>?> ReadPageAsync(int skip, int take = PageSize)
    {
        var result = await _transactionAgent.FetchPagedByAccountAsync(_account.Id, skip, take);
        if (!result.IsSuccess)
            return null;

        var transactions = result.Value!;
        await ReadNamesAsync(transactions);
        var transferAccounts = await ReadTransferAccountNamesAsync(transactions);

        return transactions.Select(tx => new TransactionListItem(
            tx, _account.CurrencyCode,
            tx.CategoryId is { } categoryId ? _categoryPaths?.GetValueOrDefault(categoryId) ?? tx.Category?.Name : null,
            tx.CounterpartyId is { } counterpartyId ? _counterpartyNames?.GetValueOrDefault(counterpartyId) : null,
            tx.LinkedTransactionId is { } linkedId ? transferAccounts.GetValueOrDefault(linkedId) : null)).ToList();
    }

    /// <summary>Reads the names of the categories and of the counterparties the first time a row needs them.</summary>
    private async Task ReadNamesAsync(IReadOnlyList<Transaction> transactions)
    {
        if (_categoryPaths is null && transactions.Any(t => t.CategoryId is not null))
        {
            var categories = await _categoryAgent.FetchAllAsync();
            if (categories.IsSuccess)
            {
                var names = categories.Value!.ToDictionary(c => c.Id, c => c.Name);
                _categoryPaths = categories.Value!.ToDictionary(
                    c => c.Id,
                    c => TransactionRowText.CategoryPath(c.Name, c.ParentId is { } parentId ? names.GetValueOrDefault(parentId) : null));
            }
        }

        if (_counterpartyNames is null && transactions.Any(t => t.CounterpartyId is not null))
        {
            var counterparties = await _counterpartyAgent.FetchAllAsync();
            if (counterparties.IsSuccess)
                _counterpartyNames = counterparties.Value!.ToDictionary(c => c.Id, c => c.Name);
        }
    }

    /// <summary>The accounts on the other side of the transfers of the page (id of the other leg → name of its account).</summary>
    private async Task<IReadOnlyDictionary<Guid, string>> ReadTransferAccountNamesAsync(IReadOnlyList<Transaction> transactions)
    {
        var otherLegs = transactions
            .Where(t => t.Type == TransactionType.Transfer && t.LinkedTransactionId.HasValue)
            .Select(t => t.LinkedTransactionId!.Value)
            .Distinct()
            .ToList();
        if (otherLegs.Count == 0)
            return new Dictionary<Guid, string>();

        var accounts = await _transactionAgent.FetchAccountIdsAsync(otherLegs);
        if (!accounts.IsSuccess)
            return new Dictionary<Guid, string>();

        var names = new Dictionary<Guid, string>();
        foreach (var (legId, accountId) in accounts.Value!)
            if (_accountNameOf(accountId) is { } name)
                names[legId] = name;
        return names;
    }
}
