using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Globalization;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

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
    private readonly Action<decimal>?       _onDataChanged;

    private Transaction? _deletedTransaction;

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
        Action<decimal>? onDataChanged = null,
        ICategoryAgent? categoryAgent = null,
        ICounterpartyAgent? counterpartyAgent = null,
        ITagAgent? tagAgent = null)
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

        Transactions.Clear();
        foreach (var tx in transactions)
        {
            var row = new TransactionRowViewModel(tx, CurrencyCode);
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

    [RelayCommand]
    private async Task OpenAddTransaction()
    {
        var vm = new AddEditTransactionViewModel(
            _accountId, CurrencyCode, CloseOverlay,
            _transactionAgent, _currencyAgent,
            categoryAgent: _categoryAgent,
            counterpartyAgent: _counterpartyAgent,
            tagAgent: _tagAgent);
        _showOverlay(vm);
        await vm.LoadAsync();
    }

    [RelayCommand]
    private async Task RequestEditTransaction(TransactionRowViewModel row)
    {
        var vm = new AddEditTransactionViewModel(
            _accountId, CurrencyCode, CloseOverlay,
            _transactionAgent, _currencyAgent,
            categoryAgent: _categoryAgent,
            counterpartyAgent: _counterpartyAgent,
            tagAgent: _tagAgent,
            editTransaction: row.OriginalTransaction);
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
            onCancel: () => _showOverlay(null));
        _showOverlay(vm);
    }

    private async Task DeleteTransactionAsync(TransactionRowViewModel row)
    {
        var result = await _transactionAgent.DeleteAsync(row.OriginalTransaction);
        if (!result.IsSuccess) return;
        _deletedTransaction = row.OriginalTransaction;
        await LoadAsync();
        _onDataChanged?.Invoke(Balance);
    }

    [RelayCommand]
    private async Task UndoDelete()
    {
        if (_deletedTransaction is null) return;
        var txToRestore     = _deletedTransaction;
        _deletedTransaction = null;
        var result = await _transactionAgent.AddAsync(txToRestore);
        if (!result.IsSuccess)
        {
            _deletedTransaction = txToRestore;
            return;
        }
        await LoadAsync();
        _onDataChanged?.Invoke(Balance);
    }

    private void CloseOverlay()
    {
        _showOverlay(null);
        _ = CloseOverlayAsync();
    }

    private async Task CloseOverlayAsync()
    {
        await LoadAsync();
        _onDataChanged?.Invoke(Balance);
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
        _onDataChanged?.Invoke(Balance);
    }
}
