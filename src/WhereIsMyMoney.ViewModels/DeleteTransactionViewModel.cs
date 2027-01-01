using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The question before a transaction is deleted ("Delete transaction: -12.50 CHF from 15.03.2026?"); it deletes the transaction when it is
/// confirmed. A transfer is deleted with its other leg, and the question says so.
/// </summary>
public partial class DeleteTransactionViewModel : ViewModelBase
{
    private readonly ITransactionAgent _transactionAgent;
    private readonly Transaction       _transaction;
    private readonly Action            _onDeleted;
    private readonly Action            _onCancel;
    private readonly bool              _isTransfer;

    /// <param name="accountCurrencyCode">The currency of the account: the amount of the question is shown in it, as on the row of the transaction.</param>
    /// <param name="onDeleted">Called when the transaction was deleted.</param>
    /// <param name="onCancel">Called when the question is cancelled.</param>
    /// <param name="isTransfer">The transaction is a leg of a transfer: its other leg is deleted too.</param>
    /// <param name="otherAccountName">For a transfer: the account of the other leg.</param>
    public DeleteTransactionViewModel(
        ITransactionAgent transactionAgent, Transaction transaction, string accountCurrencyCode, Action onDeleted, Action onCancel,
        bool isTransfer = false, string? otherAccountName = null)
    {
        _transactionAgent = transactionAgent;
        _transaction      = transaction;
        _onDeleted        = onDeleted;
        _onCancel         = onCancel;
        _isTransfer       = isTransfer;

        var row = new TransactionListItem(transaction, accountCurrencyCode);
        Title   = isTransfer ? "Delete Transfer" : "Delete Transaction";
        Message = isTransfer
            ? $"Delete transfer: {row.AmountDisplay} from {row.DateDisplay}? " +
              (string.IsNullOrWhiteSpace(otherAccountName)
                  ? "The other leg of the transfer will be deleted too."
                  : $"The other leg on {otherAccountName} will be deleted too.")
            : $"Delete transaction: {row.AmountDisplay} from {row.DateDisplay}?";
    }

    public string Title { get; }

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
                Error = _isTransfer ? "Failed to delete transfer. Please try again." : "Failed to delete transaction. Please try again.";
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
