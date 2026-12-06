using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>An account that is not selected and has transfers with the selected ones: can the user add it?</summary>
public partial class TransferAccountItemViewModel : ViewModelBase
{
    public TransferAccountItemViewModel(string id, string name, string currencyCode, bool isHidden, int transfers)
    {
        Id            = id;
        Name          = name;
        CurrencyCode  = currencyCode;
        IsHidden      = isHidden;
        TransfersText = transfers == 1 ? "1 transfer" : $"{transfers} transfers";
    }

    internal Action? Changed { get; set; }

    public string Id            { get; }
    public string Name          { get; }
    public string CurrencyCode  { get; }
    public bool   IsHidden      { get; }
    public string TransfersText { get; }

    /// <summary>Whether the account is added by "Add selected accounts"; checked at first.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;

    partial void OnIsCheckedChanged(bool value) => Changed?.Invoke();
}

/// <summary>
/// The question of the import from Debit&amp;Credit when the selected accounts have transfers to accounts that are not selected:
/// the accounts are listed, and the user may add them, go on without those transfers, or go back.
/// </summary>
public partial class DebitAndCreditTransfersPromptViewModel : ViewModelBase
{
    private readonly Action<IReadOnlyList<string>> _onAdd;
    private readonly Func<Task>                    _onProceed;
    private readonly Action                        _onCancel;

    public DebitAndCreditTransfersPromptViewModel(
        IReadOnlyList<TransferAccountItemViewModel> accounts,
        Action<IReadOnlyList<string>> onAdd, Func<Task> onProceed, Action onCancel)
    {
        Accounts   = accounts;
        _onAdd     = onAdd;
        _onProceed = onProceed;
        _onCancel  = onCancel;
        foreach (var account in accounts)
            account.Changed = () => AddSelectedCommand.NotifyCanExecuteChanged();
    }

    public string Text =>
        "The selected accounts have transfers to other accounts. If those accounts are not selected, these transfers will be omitted.";

    public IReadOnlyList<TransferAccountItemViewModel> Accounts { get; }

    private bool CanAddSelected() => Accounts.Any(a => a.IsChecked);

    /// <summary>Adds the checked accounts to the import and goes back to the window (which asks again when they have transfers of their own).</summary>
    [RelayCommand(CanExecute = nameof(CanAddSelected))]
    private void AddSelected() => _onAdd([.. Accounts.Where(a => a.IsChecked).Select(a => a.Id)]);

    /// <summary>Imports the selected accounts; the transfers to the other accounts are left out.</summary>
    [RelayCommand]
    private async Task Proceed() => await _onProceed();

    [RelayCommand]
    private void Cancel() => _onCancel();
}
