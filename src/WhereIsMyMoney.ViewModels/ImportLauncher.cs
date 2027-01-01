using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The import of transactions from JSON into an account, over the list of accounts: the screen of the text, from it the preview and the
/// screen of the prompt for an AI. After an import the preview and the screen of the text are left together, and the list is read again.
/// </summary>
public sealed class ImportLauncher
{
    private readonly ShellViewModel             _shell;
    private readonly ITransactionImportAgent    _importAgent;
    private readonly ITransactionAgent          _transactionAgent;
    private readonly IFilePicker                _picker;
    private readonly IPromptStore               _promptStore;
    private readonly Func<string, Task<bool>>   _copy;
    private readonly Func<Task>                 _onImported;

    /// <param name="copy">Puts a text in the clipboard of the system; true when it was done.</param>
    /// <param name="onImported">What is done after transactions were imported (the list of accounts is read again).</param>
    public ImportLauncher(
        ShellViewModel shell, ITransactionImportAgent importAgent, ITransactionAgent transactionAgent, IFilePicker picker,
        IPromptStore promptStore, Func<string, Task<bool>> copy, Func<Task> onImported)
    {
        _shell            = shell;
        _importAgent      = importAgent;
        _transactionAgent = transactionAgent;
        _picker           = picker;
        _promptStore      = promptStore;
        _copy             = copy;
        _onImported       = onImported;
    }

    /// <summary>Shows the screen of the text of an import into the account.</summary>
    public void Open(AccountListItem account)
    {
        ImportInputViewModel? input = null;
        input = new ImportInputViewModel(
            account.Name, _picker,
            text => InspectAsync(input!, account, text),
            onOpenPrompt: () => _ = OpenPromptAsync(),
            onClose: () => Close(input!));
        _shell.Push(input);
    }

    /// <summary>Works out what importing the text would do and shows it; returns the message for the screen of the text when that fails.</summary>
    private async Task<string?> InspectAsync(ImportInputViewModel input, AccountListItem account, string text)
    {
        var prepared = await _importAgent.PrepareAsync(account.Id, text);

        // The user may have left the screen meanwhile.
        if (!ReferenceEquals(_shell.Current, input))
            return null;
        if (!prepared.IsSuccess)
            return "Failed to read the data for the import. Please try again.";

        var plan     = prepared.Value!;
        var warnings = await DuplicateWarningsAsync(account, plan);
        if (!ReferenceEquals(_shell.Current, input))
            return null;

        ImportPreviewViewModel? preview = null;
        preview = new ImportPreviewViewModel(
            account.Name, account.CurrencyCode, plan, _importAgent, warnings,
            onClose: () =>
            {
                // after an import the screen of the text goes too: it would offer the same import again
                var done = preview!.IsDone;
                if (Close(preview) && done)
                    Close(input);
            },
            onImported: _onImported);
        _shell.Push(preview);
        return null;
    }

    /// <summary>The warning about the transactions that look already imported, or about the check that could not be done.</summary>
    private async Task<IReadOnlyList<string>> DuplicateWarningsAsync(AccountListItem account, ImportPlan plan)
    {
        if (plan.Transactions.Count == 0)
            return [];

        var existing = await _transactionAgent.FetchByAccountAsync(account.Id);
        if (!existing.IsSuccess)
            return [ImportDuplicates.NotChecked];

        var warning = ImportDuplicates.Warning(ImportDuplicates.Count(plan.Transactions, existing.Value!), plan.Transactions.Count);
        return warning is null ? [] : [warning];
    }

    private async Task OpenPromptAsync()
    {
        ImportPromptViewModel? prompt = null;
        prompt = new ImportPromptViewModel(_promptStore, _copy, onClose: () => Close(prompt!));
        _shell.Push(prompt);
        await prompt.LoadCommand.ExecuteAsync(null);
    }

    /// <summary>Takes the screen off the stack when it is the one that is shown (a second close of the same screen does nothing).</summary>
    private bool Close(ViewModelBase screen)
    {
        if (!ReferenceEquals(_shell.Current, screen))
            return false;

        _shell.Pop();
        return true;
    }
}
