using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Globalization;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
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
    public partial bool IsEmpty { get; set; } = true;

    public bool   IsNotEmpty     => !IsEmpty;
    public string BalanceDisplay => $"{Balance:N2} {CurrencyCode}";

    [ObservableProperty]
    public partial bool IsEditingBalance { get; set; }

    [ObservableProperty]
    public partial string PendingBalanceText { get; set; } = string.Empty;

    public ObservableCollection<TransactionRowViewModel> Transactions { get; } = [];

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

        Transactions.Clear();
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
            var row = new TransactionRowViewModel(tx, CurrencyCode, counterpartName, categoryPath, counterpartyName);
            if (!IsArchived)
            {
                if (tx.Type != TransactionType.BalanceAdjustment)
                    row.EditCommand = new RelayCommand(() => RequestEditTransactionCommand.Execute(row));
                row.DeleteCommand = new RelayCommand(() => RequestDeleteTransactionCommand.Execute(row));
            }
            Transactions.Add(row);
        }

        Balance = _initialBalance + transactions.Sum(tx => tx.IsDebit ? -tx.ConvertedAmount : tx.ConvertedAmount);
        IsEmpty = Transactions.Count == 0;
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
        var vm = new AddEditTransactionViewModel(
            _accountId, CurrencyCode, CloseOverlay,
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

        var vm = new AddEditTransactionViewModel(
            _accountId, CurrencyCode, CloseOverlay,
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

    private void CloseOverlay()
    {
        _showOverlay(null);
        _ = CloseOverlayAsync();
    }

    private async Task CloseOverlayAsync()
    {
        await LoadAsync();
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

        await LoadAsync();
        await NotifyDataChangedAsync();
    }
}
