using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class ConfirmDeleteTransactionViewModel : ViewModelBase
{
    private readonly Action _onConfirm;
    private readonly Action _onCancel;

    public string ConfirmMessage { get; }

    public ConfirmDeleteTransactionViewModel(
        string amountDisplay, string dateDisplay,
        Action onConfirm, Action onCancel)
    {
        ConfirmMessage = $"Delete transaction: {amountDisplay} from {dateDisplay}?";
        _onConfirm     = onConfirm;
        _onCancel      = onCancel;
    }

    [RelayCommand]
    private void Confirm() => _onConfirm();

    [RelayCommand]
    private void Cancel()   => _onCancel();
}
