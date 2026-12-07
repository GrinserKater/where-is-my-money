using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>
/// The question before an account is deleted: what is deleted with it (its transactions, and the other legs of its transfers in
/// other accounts), and that it cannot be undone.
/// </summary>
public partial class ConfirmDeleteAccountViewModel : ViewModelBase
{
    private readonly Func<Task> _onConfirm;
    private readonly Action     _onCancel;

    public string Title => "Delete Account";

    /// <summary>The question, with the number of the transactions of the account.</summary>
    public string Message { get; }

    /// <summary>What happens to the transfers of the account; null when it has none whose other leg is in another account.</summary>
    public string? TransfersMessage { get; }

    public bool HasTransfersMessage => TransfersMessage is not null;

    public ConfirmDeleteAccountViewModel(string accountName, AccountDeletionInfo info, Func<Task> onConfirm, Action onCancel)
    {
        _onConfirm = onConfirm;
        _onCancel  = onCancel;

        Message = info.TransactionCount == 0
            ? $"Delete the account \"{accountName}\"? It has no transactions. This cannot be undone."
            : $"Delete the account \"{accountName}\" and its {Plural(info.TransactionCount, "transaction")}? This cannot be undone.";

        TransfersMessage = info.TransferCount == 0 ? null : TransfersText(info);
    }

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

    [RelayCommand]
    private async Task Confirm() => await _onConfirm();

    [RelayCommand]
    private void Cancel() => _onCancel();
}
