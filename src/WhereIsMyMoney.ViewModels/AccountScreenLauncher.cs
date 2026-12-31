using WhereIsMyMoney.Core.Agents;

namespace WhereIsMyMoney.ViewModels;

/// <summary>Opens the screen of an account over the list: it builds the screen, shows it on the stack of screens and reads its first page.</summary>
public sealed class AccountScreenLauncher
{
    private readonly ShellViewModel        _shell;
    private readonly ITransactionAgent     _transactionAgent;
    private readonly ICategoryAgent        _categoryAgent;
    private readonly ICounterpartyAgent    _counterpartyAgent;
    private readonly Func<Guid, string?>   _accountNameOf;

    /// <param name="accountNameOf">The name of an account (the list of accounts knows them), for the other side of a transfer.</param>
    public AccountScreenLauncher(
        ShellViewModel shell, ITransactionAgent transactionAgent, ICategoryAgent categoryAgent, ICounterpartyAgent counterpartyAgent,
        Func<Guid, string?> accountNameOf)
    {
        _shell             = shell;
        _transactionAgent  = transactionAgent;
        _categoryAgent     = categoryAgent;
        _counterpartyAgent = counterpartyAgent;
        _accountNameOf     = accountNameOf;
    }

    /// <summary>Shows the screen of the account; the task ends when its first page was read.</summary>
    public Task Open(AccountListItem account)
    {
        AccountScreenViewModel? screen = null;
        screen = new AccountScreenViewModel(
            account, _transactionAgent, _categoryAgent, _counterpartyAgent, _accountNameOf,
            onBack: () =>
            {
                if (ReferenceEquals(_shell.Current, screen))
                    _shell.Pop();
            });
        _shell.Push(screen);
        return screen.LoadCommand.ExecuteAsync(null);
    }
}
