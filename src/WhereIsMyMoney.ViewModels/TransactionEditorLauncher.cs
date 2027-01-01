using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// Opens the form of a transaction over the screen of an account: it builds the form, shows it on the stack of screens and loads it. When the
/// transaction is saved or deleted the form is taken off the stack and the caller is told that something changed; when the form is cancelled
/// it is only taken off.
/// </summary>
public sealed class TransactionEditorLauncher
{
    private readonly ShellViewModel      _shell;
    private readonly ITransactionAgent   _transactionAgent;
    private readonly ICategoryAgent      _categoryAgent;
    private readonly ICounterpartyAgent  _counterpartyAgent;
    private readonly ITagAgent           _tagAgent;
    private readonly ICurrencyAgent      _currencyAgent;
    private readonly Func<IReadOnlyList<AccountListItem>> _accounts;

    /// <param name="accounts">The accounts of the app (the list of accounts has them), for a transfer.</param>
    public TransactionEditorLauncher(
        ShellViewModel shell, ITransactionAgent transactionAgent, ICategoryAgent categoryAgent, ICounterpartyAgent counterpartyAgent,
        ITagAgent tagAgent, ICurrencyAgent currencyAgent, Func<IReadOnlyList<AccountListItem>> accounts)
    {
        _shell             = shell;
        _transactionAgent  = transactionAgent;
        _categoryAgent     = categoryAgent;
        _counterpartyAgent = counterpartyAgent;
        _tagAgent          = tagAgent;
        _currencyAgent     = currencyAgent;
        _accounts          = accounts;
    }

    /// <summary>Shows the form of a new transaction (null) or of the given one; the task ends when the form has read what it offers.</summary>
    /// <param name="onChanged">What is done after the transaction was saved or deleted (the screen of the account is read again).</param>
    /// <param name="otherLeg">For a leg of a transfer: its other leg.</param>
    public Task Open(AccountListItem account, Transaction? transaction, Func<Task> onChanged, Transaction? otherLeg = null)
    {
        TransactionEditorViewModel? editor = null;
        void Changed()
        {
            Close(editor!);
            _ = onChanged();
        }

        editor = new TransactionEditorViewModel(
            account.Id, account.CurrencyCode, _transactionAgent, _categoryAgent, _counterpartyAgent, _tagAgent, _currencyAgent,
            _accounts().Select(a => new AccountChoice(a.Id, a.Name, a.CurrencyCode, a.IsArchived)).ToList(),
            onSaved: Changed, onCancel: () => Close(editor!), transaction, onDeleted: Changed, otherLeg);

        _shell.Push(editor);
        return editor.LoadCommand.ExecuteAsync(null);
    }

    /// <summary>Takes the form off the stack when it is the one that is shown (a second close of the same form does nothing).</summary>
    private void Close(TransactionEditorViewModel editor)
    {
        if (ReferenceEquals(_shell.Current, editor))
            _shell.Pop();
    }
}
