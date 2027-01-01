using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The preview of an import: what the file would add and what is wrong with it, then the button that does it, then the result. Nothing is
/// stored before "Import" is pressed. It says what the desktop app says about the same plan.
/// </summary>
public partial class ImportPreviewViewModel : ViewModelBase, IBackHandler
{
    private const int MaxRowsInAMessage = 8;

    private readonly ITransactionImportAgent _agent;
    private readonly ImportPlan              _plan;
    private readonly Action                  _onClose;
    private readonly Func<Task>              _onImported;

    /// <param name="extraWarnings">Warnings of the app itself (the transactions that look already imported), after those of the plan.</param>
    /// <param name="onClose">Leaves the preview (after an import: the preview and the screen of the text under it).</param>
    /// <param name="onImported">What is done once the transactions are stored (the list of accounts is read again).</param>
    public ImportPreviewViewModel(
        string accountName, string currencyCode, ImportPlan plan, ITransactionImportAgent agent, IReadOnlyList<string> extraWarnings,
        Action onClose, Func<Task> onImported)
    {
        AccountName  = accountName;
        CurrencyCode = currencyCode;
        _plan        = plan;
        _agent       = agent;
        _onClose     = onClose;
        _onImported  = onImported;

        NewCategories     = [.. plan.NewCategoryPaths];
        NewCounterparties = [.. plan.NewCounterparties.Select(c => $"{c.Name} ({(c.Kind == CounterpartyKind.Payer ? "payer" : "payee")})")];
        NewTags           = [.. plan.NewTags.Select(t => t.Name)];
        Warnings          = [.. plan.Warnings
            .GroupBy(w => (w.Field, w.Message))
            .Select(g => $"{g.Key.Message.TrimEnd('.')} ({RowsText(g.Select(w => w.Row))}).")
            .Concat(extraWarnings)];
        Errors            = [.. plan.Errors.Select(e => e.Field is null ? $"Row {e.Row}: {e.Message}" : $"Row {e.Row} · {e.Field}: {e.Message}")];
    }

    public string Title => "Import Transactions";

    public string AccountName  { get; }
    public string CurrencyCode { get; }

    // ── What the file contains ───────────────────────────────────────────────────────────

    /// <summary>What is wrong with the file as a whole (it is not a list, or the account cannot take an import); null when it could be read.</summary>
    public string? FileError    => _plan.FileError;
    public bool    HasFileError => _plan.FileError is not null;

    /// <summary>Whether the file could be read into transactions, so that there is something to summarise.</summary>
    public bool HasSummary => !HasFileError;

    public int TransactionCount => _plan.Transactions.Count;

    public string SummaryText => TransactionCount == 0
        ? "No transaction can be imported."
        : $"{Plural(TransactionCount, "transaction")} to import: {_plan.IncomeCount} income, {_plan.ExpenseCount} {(_plan.ExpenseCount == 1 ? "expense" : "expenses")}";

    public string? DateRangeText => _plan.FirstDate is { } first && _plan.LastDate is { } last
        ? first == last ? Format(first) : $"{Format(first)} – {Format(last)}"
        : null;

    public bool HasDateRange => DateRangeText is not null;

    public IReadOnlyList<string> NewCategories     { get; }
    public IReadOnlyList<string> NewCounterparties { get; }
    public IReadOnlyList<string> NewTags           { get; }

    public bool HasNewCategories     => NewCategories.Count > 0;
    public bool HasNewCounterparties => NewCounterparties.Count > 0;
    public bool HasNewTags           => NewTags.Count > 0;

    public string NewCategoriesHeader     => $"New categories ({NewCategories.Count})";
    public string NewCounterpartiesHeader => $"New counterparties ({NewCounterparties.Count})";
    public string NewTagsHeader           => $"New tags ({NewTags.Count})";

    public IReadOnlyList<string> Warnings    { get; }
    public bool                  HasWarnings => Warnings.Count > 0;

    public IReadOnlyList<string> Errors      { get; }
    public bool                  HasProblems => Errors.Count > 0;

    public string ErrorsHeader => Errors.Count == 1
        ? "1 problem found. Nothing can be imported until it is fixed."
        : $"{Errors.Count} problems found. Nothing can be imported until they are fixed.";

    // ── Doing the import ─────────────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial bool IsImporting { get; private set; }

    /// <summary>The transactions were stored: the preview shows the result and only "OK" is left.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreview))]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial bool IsDone { get; private set; }

    [ObservableProperty]
    public partial string? ResultText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveError))]
    public partial string? SaveError { get; private set; }

    public bool HasSaveError => SaveError is not null;

    public bool IsPreview => !IsDone;

    private bool CanImport() => !_plan.HasErrors && TransactionCount > 0 && !IsImporting && !IsDone;

    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task Import()
    {
        SaveError   = null;
        IsImporting = true;
        try
        {
            var result = await _agent.ImportAsync(_plan);
            if (!result.IsSuccess)
            {
                SaveError = "Failed to import the transactions. Nothing was saved. Please try again.";
                return;
            }

            ResultText = $"Imported {Plural(result.Value, "transaction")}.";
            IsDone     = true;
            await _onImported();
        }
        finally
        {
            IsImporting = false;
        }
    }

    /// <summary>The "Close" of the preview and the "OK" of the result.</summary>
    [RelayCommand]
    private void Close() => _onClose();

    /// <summary>"Back" after the import leaves the preview for good (going back to the text would offer the same import again).</summary>
    public bool TryGoBack()
    {
        if (!IsDone)
            return false;

        _onClose();
        return true;
    }

    // ── Texts ────────────────────────────────────────────────────────────────────────────

    private static string Plural(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    private static string Format(DateTime date) => date.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"row 3" or "rows 1, 5, 9 and 4 more".</summary>
    private static string RowsText(IEnumerable<int> rows)
    {
        var list = rows.ToList();
        if (list.Count == 1)
            return $"row {list[0]}";

        var shown = string.Join(", ", list.Take(MaxRowsInAMessage));
        return list.Count > MaxRowsInAMessage ? $"rows {shown} and {list.Count - MaxRowsInAMessage} more" : $"rows {shown}";
    }
}
