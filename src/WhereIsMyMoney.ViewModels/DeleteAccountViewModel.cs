using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The question before an account is deleted: what is deleted with it (its transactions, and the other legs of its transfers in other
/// accounts), and that it cannot be undone. It asks the agent what would be deleted, and deletes the account when it is confirmed.
/// </summary>
public partial class DeleteAccountViewModel : ViewModelBase
{
    private readonly IAccountAgent _accountAgent;
    private readonly Account       _account;
    private readonly Action        _onDeleted;
    private readonly Action        _onCancel;

    public DeleteAccountViewModel(IAccountAgent accountAgent, Account account, Action onDeleted, Action onCancel)
    {
        _accountAgent = accountAgent;
        _account      = account;
        _onDeleted    = onDeleted;
        _onCancel     = onCancel;
    }

    public string Title => "Delete Account";

    /// <summary>The question, with the number of the transactions of the account; empty until the agent has said what would be deleted.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>What happens to the transfers of the account; null when it has none whose other leg is in another account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTransfersMessage))]
    public partial string? TransfersMessage { get; private set; }

    public bool HasTransfersMessage => TransfersMessage is not null;

    /// <summary>Said under the question when what would be deleted cannot be read or the account cannot be deleted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; private set; }

    public bool HasError => Error is not null;

    /// <summary>The agent has said what would be deleted, so the account can be deleted.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool IsReady { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    public partial bool IsDeleting { get; private set; }

    /// <summary>Asks what would be deleted with the account.</summary>
    [RelayCommand]
    private async Task Load()
    {
        Error = null;
        var info = await _accountAgent.DescribeDeletionAsync(_account.Id);
        if (!info.IsSuccess)
        {
            IsReady = false;
            Error   = "Failed to read the account. Please try again.";
            return;
        }

        var value = info.Value!;
        Message = value.TransactionCount == 0
            ? $"Delete the account \"{_account.Name}\"? It has no transactions. This cannot be undone."
            : $"Delete the account \"{_account.Name}\" and its {Plural(value.TransactionCount, "transaction")}? This cannot be undone.";
        TransfersMessage = value.TransferCount == 0 ? null : TransfersText(value);
        IsReady          = true;
    }

    private bool CanConfirm() => IsReady && !IsDeleting;

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task Confirm()
    {
        Error      = null;
        IsDeleting = true;
        try
        {
            var result = await _accountAgent.DeleteAccountAsync(_account);
            if (!result.IsSuccess)
            {
                Error = "Failed to delete account. Please try again.";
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

    /// <summary>"3 of them are transfers: their other legs in the accounts Savings (2) and Rent (1) are deleted too, and the balances of those accounts change."</summary>
    private static string TransfersText(AccountDeletionInfo info)
    {
        var transfers = info.TransferCount;
        var accounts  = info.OtherAccounts.Select(a => $"{a.AccountName} ({a.Legs})").ToList();
        var one       = accounts.Count == 1;

        var subject = transfers == 1 ? "1 of them is a transfer: its other leg" : $"{transfers} of them are transfers: their other legs";
        var where   = one ? $"the account {accounts[0]}" : $"the accounts {Join(accounts)}";
        var verb    = transfers == 1 ? "is" : "are";
        var balance = one ? "the balance of that account changes" : "the balances of those accounts change";
        return $"{subject} in {where} {verb} deleted too, and {balance}.";
    }

    /// <summary>"A (2)", "A (2) and B (1)", "A (2), B (1) and C (1)".</summary>
    private static string Join(IReadOnlyList<string> parts) =>
        parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";

    private static string Plural(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";
}
