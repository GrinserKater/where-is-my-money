using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class TransactionListViewModel : ViewModelBase
{
    private readonly Guid              _accountId;
    private readonly decimal           _initialBalance;
    private readonly ITransactionAgent _transactionAgent;
    private readonly ICurrencyAgent    _currencyAgent;
    private readonly Action<decimal>?  _onDataChanged;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverlayVisible))]
    public partial ViewModelBase? ActiveOverlay { get; set; }

    public bool   IsNotEmpty       => !IsEmpty;
    public bool   IsOverlayVisible => ActiveOverlay is not null;
    public string BalanceDisplay   => $"{Balance:N2} {CurrencyCode}";

    public ObservableCollection<TransactionRowViewModel> Transactions { get; } = [];

    public TransactionListViewModel(
        Guid accountId, string accountName, string currencyCode,
        decimal initialBalance, bool isArchived,
        ITransactionAgent transactionAgent, ICurrencyAgent currencyAgent,
        Action<decimal>? onDataChanged = null)
    {
        _accountId        = accountId;
        _initialBalance   = initialBalance;
        _transactionAgent = transactionAgent;
        _currencyAgent    = currencyAgent;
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
            Transactions.Add(new TransactionRowViewModel(tx, CurrencyCode));

        Balance = _initialBalance + transactions.Sum(tx => tx.IsDebit ? -tx.ConvertedAmount : tx.ConvertedAmount);
        IsEmpty = Transactions.Count == 0;
    }

    [RelayCommand]
    private async Task OpenAddTransaction()
    {
        var vm = new AddEditTransactionViewModel(
            _accountId, CurrencyCode, CloseOverlay,
            _transactionAgent, _currencyAgent);
        ActiveOverlay = vm;
        await vm.LoadAsync();
    }

    private void CloseOverlay()
    {
        ActiveOverlay = null;
        _ = CloseOverlayAsync();
    }

    private async Task CloseOverlayAsync()
    {
        await LoadAsync();
        _onDataChanged?.Invoke(Balance);
    }
}
