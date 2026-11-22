using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class ConfirmDeleteTransactionViewModel : ViewModelBase
{
    private readonly Action _onConfirm;
    private readonly Action _onCancel;

    public string Title { get; }
    public string ConfirmMessage { get; }

    /// <param name="otherAccountName">For a transfer leg: the account of the other leg, which is deleted too.</param>
    public ConfirmDeleteTransactionViewModel(
        string amountDisplay, string dateDisplay,
        Action onConfirm, Action onCancel,
        bool isTransfer = false, string? otherAccountName = null)
    {
        Title = isTransfer ? "Delete Transfer" : "Delete Transaction";
        ConfirmMessage = isTransfer
            ? $"Delete transfer: {amountDisplay} from {dateDisplay}? " +
              (string.IsNullOrWhiteSpace(otherAccountName)
                  ? "The other leg of the transfer will be deleted too."
                  : $"The other leg on {otherAccountName} will be deleted too.")
            : $"Delete transaction: {amountDisplay} from {dateDisplay}?";
        _onConfirm     = onConfirm;
        _onCancel      = onCancel;
    }

    [RelayCommand]
    private void Confirm() => _onConfirm();

    [RelayCommand]
    private void Cancel()   => _onCancel();
}
