using WhereIsMyMoney.Core.Agents;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// Opens the screen of an account over the list: it builds the screen, shows it on the stack of screens and reads its first page. The forms
/// of the transactions open over the screen; when something was changed there, the screen reads its rows and its balance again, and when the
/// screen is left the list of accounts is told, so that it shows the new balances.
/// </summary>
public sealed class AccountScreenLauncher
{
    private readonly ShellViewModel             _shell;
    private readonly ITransactionAgent          _transactionAgent;
    private readonly ICategoryAgent             _categoryAgent;
    private readonly ICounterpartyAgent         _counterpartyAgent;
    private readonly Func<Guid, string?>        _accountNameOf;
    private readonly TransactionEditorLauncher  _editors;
    private readonly Func<Task>                 _onChanged;

    /// <param name="accounts">The accounts of the app (the list of accounts has them), for a transfer.</param>
    /// <param name="accountNameOf">The name of an account (the list of accounts knows them), for the other side of a transfer.</param>
    /// <param name="onChanged">What is done when a screen is left after a transaction was changed on it (the list of accounts is read again).</param>
    public AccountScreenLauncher(
        ShellViewModel shell, ITransactionAgent transactionAgent, ICategoryAgent categoryAgent, ICounterpartyAgent counterpartyAgent,
        ITagAgent tagAgent, ICurrencyAgent currencyAgent, Func<IReadOnlyList<AccountListItem>> accounts, Func<Guid, string?> accountNameOf, Func<Task> onChanged)
    {
        _shell             = shell;
        _transactionAgent  = transactionAgent;
        _categoryAgent     = categoryAgent;
        _counterpartyAgent = counterpartyAgent;
        _accountNameOf     = accountNameOf;
        _onChanged         = onChanged;
        _editors           = new TransactionEditorLauncher(shell, transactionAgent, categoryAgent, counterpartyAgent, tagAgent, currencyAgent, accounts);
    }

    /// <summary>Shows the screen of the account; the task ends when its first page was read.</summary>
    public Task Open(AccountListItem account)
    {
        AccountScreenViewModel? screen = null;
        var changed = false;
        screen = new AccountScreenViewModel(
            account, _transactionAgent, _categoryAgent, _counterpartyAgent, _accountNameOf,
            onBack: () =>
            {
                if (!ReferenceEquals(_shell.Current, screen))
                    return;

                _shell.Pop();
                if (changed)
                    _ = _onChanged();
            },
            openEditor: (transaction, otherLeg) => _editors.Open(account, transaction, () =>
            {
                changed = true;
                return screen!.Refresh();
            }, otherLeg));
        _shell.Push(screen);
        return screen.LoadCommand.ExecuteAsync(null);
    }
}
