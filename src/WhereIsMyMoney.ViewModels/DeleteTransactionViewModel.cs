using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>The question before a transaction is deleted ("Delete transaction: -12.50 CHF from 15.03.2026?"); it deletes the transaction when it is confirmed.</summary>
public partial class DeleteTransactionViewModel : ViewModelBase
{
    private readonly ITransactionAgent _transactionAgent;
    private readonly Transaction       _transaction;
    private readonly Action            _onDeleted;
    private readonly Action            _onCancel;

    /// <param name="accountCurrencyCode">The currency of the account: the amount of the question is shown in it, as on the row of the transaction.</param>
    /// <param name="onDeleted">Called when the transaction was deleted.</param>
    /// <param name="onCancel">Called when the question is cancelled.</param>
    public DeleteTransactionViewModel(
        ITransactionAgent transactionAgent, Transaction transaction, string accountCurrencyCode, Action onDeleted, Action onCancel)
    {
        _transactionAgent = transactionAgent;
        _transaction      = transaction;
        _onDeleted        = onDeleted;
        _onCancel         = onCancel;

        var row = new TransactionListItem(transaction, accountCurrencyCode);
        Message = $"Delete transaction: {row.AmountDisplay} from {row.DateDisplay}?";
    }

    public string Title => "Delete Transaction";

    public string Message { get; }

    /// <summary>Said under the question when the transaction could not be deleted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; private set; }

    public bool HasError => Error is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool IsDeleting { get; private set; }

    private bool CanConfirm() => !IsDeleting;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        Error      = null;
        IsDeleting = true;
        try
        {
            var result = await _transactionAgent.DeleteAsync(_transaction);
            if (!result.IsSuccess)
            {
                Error = "Failed to delete transaction. Please try again.";
                return;
            }
        }
        finally
        {
            IsDeleting = false;
        }

        _onDeleted();
    }

    [RelayCommand]
    private void Cancel() => _onCancel();
}
