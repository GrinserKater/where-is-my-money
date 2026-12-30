using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// Opens the form of an account over the list: it builds the form, shows it on the stack of screens and loads it. When the form is saved
/// or cancelled it is taken off the stack, and after a save the list is read again.
/// </summary>
public sealed class AccountEditorLauncher
{
    private readonly ShellViewModel     _shell;
    private readonly IAccountAgent      _accountAgent;
    private readonly IAccountGroupAgent _groupAgent;
    private readonly ICurrencyAgent     _currencyAgent;
    private readonly ITransactionAgent  _transactionAgent;
    private readonly Func<Task>         _onSaved;

    /// <param name="onSaved">What is done after an account was saved (the list is read again).</param>
    public AccountEditorLauncher(
        ShellViewModel shell, IAccountAgent accountAgent, IAccountGroupAgent groupAgent, ICurrencyAgent currencyAgent,
        ITransactionAgent transactionAgent, Func<Task> onSaved)
    {
        _shell            = shell;
        _accountAgent     = accountAgent;
        _groupAgent       = groupAgent;
        _currencyAgent    = currencyAgent;
        _transactionAgent = transactionAgent;
        _onSaved          = onSaved;
    }

    /// <summary>Shows the form of a new account (null) or of the given one; the task ends when the form has read what it offers.</summary>
    public Task Open(Account? account)
    {
        AccountEditorViewModel? editor = null;
        editor = new AccountEditorViewModel(
            _accountAgent, _groupAgent, _currencyAgent, _transactionAgent,
            onSaved: () =>
            {
                Close(editor!);
                _ = _onSaved();
            },
            onCancel: () => Close(editor!),
            account);

        _shell.Push(editor);
        return editor.LoadCommand.ExecuteAsync(null);
    }

    /// <summary>Takes the form off the stack when it is the one that is shown (a second close of the same form does nothing).</summary>
    private void Close(AccountEditorViewModel editor)
    {
        if (ReferenceEquals(_shell.Current, editor))
            _shell.Pop();
    }
}
