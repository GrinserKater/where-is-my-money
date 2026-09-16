using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereIsMyMoney.Core.Agents;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class TransactionListViewModel : ViewModelBase
{
    private readonly Guid              _accountId;
    private readonly decimal           _initialBalance;
    private readonly ITransactionAgent _transactionAgent;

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

    public ObservableCollection<TransactionRowViewModel> Transactions { get; } = [];

    public TransactionListViewModel(
        Guid accountId, string accountName, string currencyCode,
        decimal initialBalance, bool isArchived,
        ITransactionAgent transactionAgent)
    {
        _accountId        = accountId;
        _initialBalance   = initialBalance;
        _transactionAgent = transactionAgent;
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
}
