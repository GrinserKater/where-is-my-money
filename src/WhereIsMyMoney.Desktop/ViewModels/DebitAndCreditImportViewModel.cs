using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Services;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>Where the window of the import from Debit&amp;Credit is.</summary>
public enum DebitAndCreditImportStage
{
    /// <summary>Reading the database.</summary>
    Loading,
    /// <summary>The database could not be read: the reason and the way to another file.</summary>
    Failed,
    /// <summary>The accounts, the range and the preview: the user decides.</summary>
    Choosing,
    /// <summary>Storing; nothing can be done meanwhile.</summary>
    Importing,
    /// <summary>The result.</summary>
    Done,
}

/// <summary>
/// The import from Debit&amp;Credit (#58): reads the database, lets the user choose the accounts, what they become and the range
/// of dates, shows what that would do, and does it. Nothing is stored before "Import" is pressed.
/// </summary>
public partial class DebitAndCreditImportViewModel : ViewModelBase
{
    private readonly IDebitAndCreditImportAgent _agent;
    private readonly IFilePicker                _picker;
    private readonly IFileRevealer              _revealer;
    private readonly Action                     _onClose;
    private readonly Func<Task>                 _onImported;
    private readonly TimeZoneInfo               _zone;

    private DebitAndCreditSource?     _source;
    private DebitAndCreditImportPlan? _plan;
    private bool _suspend;
    private bool _didImport;

    public string Title => "Import from Debit&Credit";

    public DebitAndCreditImportViewModel(
        IDebitAndCreditImportAgent agent, IFilePicker picker, IFileRevealer revealer,
        Action onClose, Func<Task> onImported, TimeZoneInfo? timeZone = null)
    {
        _agent      = agent;
        _picker     = picker;
        _revealer   = revealer;
        _onClose    = onClose;
        _onImported = onImported;
        _zone       = timeZone ?? TimeZoneInfo.Local;
    }

    // ── Where the window is ──────────────────────────────────────────────────────────────

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading))]
    [NotifyPropertyChangedFor(nameof(IsFailed))]
    [NotifyPropertyChangedFor(nameof(IsChoosing))]
    [NotifyPropertyChangedFor(nameof(IsImporting))]
    [NotifyPropertyChangedFor(nameof(IsDone))]
    [NotifyPropertyChangedFor(nameof(ShowsButtons))]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ChooseAnotherFileCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeselectAllCommand))]
    public partial DebitAndCreditImportStage Stage { get; set; } = DebitAndCreditImportStage.Loading;

    public bool IsLoading   => Stage == DebitAndCreditImportStage.Loading;
    public bool IsFailed    => Stage == DebitAndCreditImportStage.Failed;
    public bool IsChoosing  => Stage == DebitAndCreditImportStage.Choosing;
    public bool IsImporting => Stage == DebitAndCreditImportStage.Importing;
    public bool IsDone      => Stage == DebitAndCreditImportStage.Done;

    /// <summary>The buttons "Cancel" and "Import" are there while the user is reading or choosing.</summary>
    public bool ShowsButtons => IsLoading || IsChoosing;

    // ── Reading ──────────────────────────────────────────────────────────────────────────

    [ObservableProperty]
    public partial string? FailureText { get; set; }

    [ObservableProperty]
    public partial string SourcePath { get; set; } = string.Empty;

    public List<DebitAndCreditAccountRowViewModel> Accounts { get; private set; } = [];

    /// <summary>Reads the database at <paramref name="path"/>, or the live one when there is no path. Starts the window from the beginning.</summary>
    public async Task LoadAsync(string? path = null)
    {
        Stage       = DebitAndCreditImportStage.Loading;
        FailureText = null;
        SaveError   = null;

        var read = await _agent.ReadAsync(path);
        if (!read.IsSuccess)
        {
            FailureText = FailureTextOf(read.Error!);
            Stage       = DebitAndCreditImportStage.Failed;
            return;
        }

        _source    = read.Value!;
        SourcePath = _source.Path;

        _suspend = true;
        try
        {
            // The first plan, with everything selected and no range, tells the accounts and the whole range of the database.
            var all = _agent.Plan(_source, new DebitAndCreditImportRequest
            {
                Accounts = _source.DefaultChoices, TimeZone = _zone,
            });
            Accounts = [.. all.Accounts.Select(a => NewRow(a.Source))];
            foreach (var row in Accounts) row.Changed = Recalculate;
            From = all.FirstDate?.ToDateTime(TimeOnly.MinValue);
            To   = all.LastDate?.ToDateTime(TimeOnly.MinValue);
        }
        finally
        {
            _suspend = false;
        }

        OnPropertyChanged(nameof(Accounts));
        Recalculate();
        Stage = DebitAndCreditImportStage.Choosing;
    }

    private DebitAndCreditAccountRowViewModel NewRow(DebitAndCreditAccountInfo account)
    {
        var create  = new AccountChoiceItem(AccountChoice.CreateNew, "Create new account");
        var choices = new List<AccountChoiceItem> { create };

        // The account to use by default, and the accounts of the same currency and name (ignoring the case and the spaces around).
        var suggested = _source!.DefaultChoices[account.Id];
        var existing  = _source.Context.Accounts
            .Where(a => a.Id == suggested.ExistingAccountId
                     || (!a.IsArchived
                         && string.Equals(a.Currency.Code, account.CurrencyCode, StringComparison.OrdinalIgnoreCase)
                         && string.Equals(a.Name.Trim(), account.Name.Trim(), StringComparison.OrdinalIgnoreCase)));
        choices.AddRange(existing.Select(a => new AccountChoiceItem(AccountChoice.AssignTo(a.Id), $"Use existing account \"{a.Name}\"")));

        return new DebitAndCreditAccountRowViewModel(account, choices, choices.First(c => c.Choice == suggested));
    }

    private static string FailureTextOf(Exception error) => error is DebitAndCreditSourceException source
        ? source.Message + source.Kind switch
        {
            DebitAndCreditSourceError.NotFound      => " If Debit&Credit keeps its data elsewhere, choose the file yourself.",
            DebitAndCreditSourceError.Unreadable    => " Check that Where is My Money may read the data of Debit&Credit (System Settings → Privacy & Security), or choose a backup file.",
            DebitAndCreditSourceError.UnknownSchema => " Nothing was changed.",
            _                                       => " Nothing was changed. Try a backup file.",
        }
        : "Failed to read the data. Please try again.";

    private bool CanChooseAnotherFile() => IsFailed || IsChoosing;

    [RelayCommand(CanExecute = nameof(CanChooseAnotherFile))]
    private async Task ChooseAnotherFile()
    {
        var path = await _picker.PickDebitAndCreditDatabaseAsync();
        if (path is null) return;

        await LoadAsync(path);
    }

    // ── The range ────────────────────────────────────────────────────────────────────────

    /// <summary>The first and the last day to import (the days of this computer), both included; empty means no limit.</summary>
    [ObservableProperty]
    public partial DateTime? From { get; set; }

    [ObservableProperty]
    public partial DateTime? To { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRangeError))]
    public partial string? RangeError { get; set; }

    public bool HasRangeError => RangeError is not null;

    partial void OnFromChanged(DateTime? value) => Recalculate();

    partial void OnToChanged(DateTime? value) => Recalculate();

    // ── The preview ──────────────────────────────────────────────────────────────────────

    [ObservableProperty] public partial string ToImportText        { get; set; } = string.Empty;
    [ObservableProperty] public partial string AlreadyImportedText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOmitted))]
    public partial string OmittedHeader { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<string> OmittedReasons { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasErrorReasons))]
    public partial string ErrorsHeader { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<string> ErrorReasons { get; set; } = [];

    [ObservableProperty]
    public partial string CreatedText { get; set; } = string.Empty;

    public bool HasOmitted => OmittedReasons.Count > 0;
    public bool HasErrorReasons => ErrorReasons.Count > 0;

    private DebitAndCreditImportRequest BuildRequest() => new()
    {
        Accounts = Accounts.Where(a => a.IsSelected).ToDictionary(a => a.Id, a => a.SelectedChoice.Choice),
        From     = From is { } from ? DateOnly.FromDateTime(from) : null,
        To       = To is { } to ? DateOnly.FromDateTime(to) : null,
        TimeZone = _zone,
    };

    /// <summary>Plans again after the selection, a choice or the range has changed, and shows the new numbers.</summary>
    private void Recalculate()
    {
        if (_suspend || _source is null) return;

        RangeError = From is { } from && To is { } to && from > to ? "The first day is after the last day." : null;
        _plan = _agent.Plan(_source, BuildRequest());

        foreach (var row in Accounts)
            row.Apply(_plan.Accounts.Single(a => a.Source.Id == row.Id));

        ToImportText        = $"To import: {DebitAndCreditAccountRowViewModel.Plural(_plan.Transactions.Count, "transaction")}";
        AlreadyImportedText = $"Already imported: {_plan.AlreadyImportedCount}";
        OmittedHeader       = $"Left out: {_plan.Omitted.Count}";
        OmittedReasons      = Grouped(_plan.Omitted);
        ErrorsHeader        = $"Errors: {_plan.Errors.Count}";
        ErrorReasons        = Grouped(_plan.Errors);
        CreatedText         = $"New: {CreatedOf(_plan.NewAccounts.Count, _plan.NewCategories.Count, _plan.NewCounterparties.Count, _plan.NewTags.Count)}";
        ImportCommand.NotifyCanExecuteChanged();
        SelectAllCommand.NotifyCanExecuteChanged();
        DeselectAllCommand.NotifyCanExecuteChanged();
    }

    // ── Selecting all the accounts, or none ──────────────────────────────────────────────

    private bool CanSelectAll()   => IsChoosing && Prompt is null && Accounts.Any(a => !a.IsSelected);
    private bool CanDeselectAll() => IsChoosing && Prompt is null && Accounts.Any(a => a.IsSelected);

    /// <summary>"Select all": every account, whatever was selected before. What every account becomes is not changed.</summary>
    [RelayCommand(CanExecute = nameof(CanSelectAll))]
    private void SelectAll() => SetAllSelected(true);

    /// <summary>"Deselect all": removes all the checks.</summary>
    [RelayCommand(CanExecute = nameof(CanDeselectAll))]
    private void DeselectAll() => SetAllSelected(false);

    /// <summary>Sets the selection of every account and plans once, not once for every account.</summary>
    private void SetAllSelected(bool selected)
    {
        _suspend = true;
        try
        {
            foreach (var row in Accounts)
                row.IsSelected = selected;
        }
        finally
        {
            _suspend = false;
        }

        Recalculate();
    }

    /// <summary>"3 × The amount is 0.": the same reason once, with how often it happens.</summary>
    private static List<string> Grouped(IEnumerable<DebitAndCreditIssue> issues) =>
        issues.GroupBy(i => i.Reason).Select(g => $"{g.Count()} × {g.Key}").ToList();

    private static string CreatedOf(int accounts, int categories, int counterparties, int tags) =>
        $"{DebitAndCreditAccountRowViewModel.Plural(accounts, "account")}, {(categories == 1 ? "1 category" : $"{categories} categories")}, " +
        $"{counterparties} payees and payers, {DebitAndCreditAccountRowViewModel.Plural(tags, "tag")}";

    // ── Importing ────────────────────────────────────────────────────────────────────────

    /// <summary>Whether "Import" can be pressed: there is something to store, and the range makes sense.</summary>
    public bool CanImport =>
        IsChoosing && Prompt is null && RangeError is null && _plan is { } plan
        && (plan.Transactions.Count > 0 || plan.NewAccounts.Count > 0);

    // ── The question about the transfers ─────────────────────────────────────────────────

    /// <summary>The question that is open over the window; null when there is none. The window under it cannot be touched.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPromptOpen))]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeselectAllCommand))]
    public partial DebitAndCreditTransfersPromptViewModel? Prompt { get; set; }

    public bool IsPromptOpen => Prompt is not null;

    /// <summary>
    /// The accounts that are not selected and have transfers with the selected ones (the transfers that are in WIMM already are not
    /// counted), with the number of those transfers, in the order of the original.
    /// </summary>
    private List<TransferAccountItemViewModel> AccountsMissingForTransfers()
    {
        var counts = new Dictionary<string, int>();
        foreach (var account in _plan!.Accounts)   // only the selected accounts have such transfers
            foreach (var note in account.UnselectedTransfers)
                counts[note.OtherAccount.Id] = counts.GetValueOrDefault(note.OtherAccount.Id) + note.Count;

        return [.. Accounts
            .Where(a => counts.ContainsKey(a.Id))
            .Select(a => new TransferAccountItemViewModel(a.Id, a.Name, a.CurrencyCode, a.IsHidden, counts[a.Id]))];
    }

    /// <summary>Opens the question when there is something to ask; returns whether it did.</summary>
    private bool AskAboutTransfers()
    {
        var missing = AccountsMissingForTransfers();
        if (missing.Count == 0) return false;

        Prompt = new DebitAndCreditTransfersPromptViewModel(missing, AddAccounts, ImportWithoutThoseTransfers, () => Prompt = null);
        return true;
    }

    /// <summary>"Add selected accounts": selects them and checks again, because they may have transfers of their own.</summary>
    private void AddAccounts(IReadOnlyList<string> ids)
    {
        Prompt   = null;
        _suspend = true;
        try
        {
            foreach (var row in Accounts.Where(a => ids.Contains(a.Id)))
                row.IsSelected = true;
        }
        finally
        {
            _suspend = false;
        }

        Recalculate();
        AskAboutTransfers();
    }

    /// <summary>"Proceed with the accounts selected".</summary>
    private async Task ImportWithoutThoseTransfers()
    {
        Prompt = null;
        await ImportNow();
    }

    [ObservableProperty]
    public partial string? SaveError { get; set; }

    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task Import()
    {
        // The button follows CanImport, but the command can also be run directly.
        if (!CanImport || _source is null) return;

        if (AskAboutTransfers()) return;
        await ImportNow();
    }

    /// <summary>Stores what the preview shows; the question about the transfers was answered, or was not needed.</summary>
    private async Task ImportNow()
    {
        if (_source is null) return;

        SaveError = null;
        Stage     = DebitAndCreditImportStage.Importing;
        var result = await _agent.ImportAsync(_source, BuildRequest());
        if (!result.IsSuccess)
        {
            SaveError = "Failed to import. Nothing was imported. Please try again.";
            Stage     = DebitAndCreditImportStage.Choosing;
            return;
        }

        Summary     = result.Value!;
        _didImport  = true;
        ResultLines = ResultLinesOf(Summary);
        LogError    = Summary.LogError is null ? null : $"The log could not be written: {Summary.LogError}";
        Stage       = DebitAndCreditImportStage.Done;
        OnPropertyChanged(nameof(HasLog));
        OnPropertyChanged(nameof(HasLogError));
        ShowLogCommand.NotifyCanExecuteChanged();
    }

    // ── The result ───────────────────────────────────────────────────────────────────────

    [ObservableProperty]
    public partial DebitAndCreditImportSummary? Summary { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> ResultLines { get; set; } = [];

    [ObservableProperty]
    public partial string? LogError { get; set; }

    public bool HasLogError => LogError is not null;
    public bool HasLog      => Summary?.LogPath is not null;

    private static List<string> ResultLinesOf(DebitAndCreditImportSummary summary)
    {
        var lines = new List<string>
        {
            $"Imported: {DebitAndCreditAccountRowViewModel.Plural(summary.Imported, "transaction")}",
            $"Already imported: {summary.AlreadyImported}",
            $"Left out: {summary.Omitted}",
        };
        if (summary.OmittedTransfers > 0)
            lines.Add($"Transfers left out, the other account was not selected: {summary.OmittedTransfers}");
        lines.Add($"Errors: {summary.Errors}");
        lines.Add($"Created: {CreatedOf(summary.NewAccounts, summary.NewCategories, summary.NewCounterparties, summary.NewTags)}");
        return lines;
    }

    [RelayCommand(CanExecute = nameof(HasLog))]
    private void ShowLog() => _revealer.Reveal(Summary!.LogPath!);

    /// <summary>Closes the window; not while it imports. After an import the application loads its data again (there are new accounts).</summary>
    [RelayCommand]
    private async Task Close()
    {
        if (IsImporting) return;
        if (Prompt is not null)
        {
            // The question closes first; the window stays as it was.
            Prompt = null;
            return;
        }

        _onClose();
        if (_didImport)
            await _onImported();
    }
}
