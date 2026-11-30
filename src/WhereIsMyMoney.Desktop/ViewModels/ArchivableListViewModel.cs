using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>
/// Management screen over a list of named items that can be added, renamed, archived or deleted
/// (categories, payees, payers). Derived view models decide how the list is arranged and which extra rules apply.
/// </summary>
public abstract partial class ArchivableListViewModel<TModel, TRow>(IArchivableAgent<TModel> agent, Action onClose)
    : ViewModelBase, IArchivableListViewModel
    where TModel : class
    where TRow : ArchivableRowViewModel
{
    private IReadOnlyDictionary<Guid, int> _transactionCounts = new Dictionary<Guid, int>();

    protected IArchivableAgent<TModel> Agent => agent;

    public ObservableCollection<TRow> Items { get; } = [];

    IEnumerable<ArchivableRowViewModel> IArchivableListViewModel.Rows => Items;

    public abstract string Title { get; }

    /// <summary>Lower-case singular noun used in messages, e.g. "category".</summary>
    protected abstract string ItemNoun { get; }

    /// <summary>Longest name accepted for an item, or null when there is no limit.</summary>
    protected virtual int? MaxNameLength => null;

    public string AddButtonText   => $"Add {Capitalized(ItemNoun)}";
    public string EmptyText       => $"No {Title.ToLowerInvariant()} yet. Add one below.";
    public string NamePlaceholder => $"{Capitalized(ItemNoun)} name";

    private static string Capitalized(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>The longest name the name boxes take; 0 means no limit.</summary>
    public int NameMaxLength => MaxNameLength ?? 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmAddCommand))]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsAdding { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    /// <summary>The last error, wherever it is shown (see <see cref="AddFormError"/>, <see cref="ListError"/> and the rows).</summary>
    [ObservableProperty]
    public partial string? Error { get; set; }

    // Who the error is about: the add form (this), a row being renamed, or nobody (the list). The error is shown next to it.
    private object? _errorOwner;

    public string? AddFormError => ReferenceEquals(_errorOwner, this) ? Error : null;
    public string? ListError    => _errorOwner is null ? Error : null;

    private void ShowError(string? message, object? owner = null)
    {
        if (_errorOwner is ArchivableRowViewModel previous && !ReferenceEquals(previous, owner))
            previous.EditError = null;

        _errorOwner = message is null ? null : owner;
        Error       = message;
        if (owner is ArchivableRowViewModel row)
            row.EditError = message;

        OnPropertyChanged(nameof(AddFormError));
        OnPropertyChanged(nameof(ListError));
    }

    protected abstract void Populate(IReadOnlyList<TModel> models);
    protected abstract TModel ToModel(TRow row);
    protected abstract TModel CreateModel(string name);
    protected abstract TModel CreateEditedModel(TRow row, string name);
    protected abstract string? ValidateNew(string name);
    protected abstract string? ValidateEdit(TRow row, string name);

    protected virtual void ResetAddForm() { }

    protected virtual void StartEdit(TRow row)
    {
        row.PendingName = row.Name;
        row.IsEditing   = true;
    }

    protected virtual void CancelEdit(TRow row)
    {
        row.PendingName = row.Name;
        row.IsEditing   = false;
        if (ReferenceEquals(_errorOwner, row))
            ShowError(null);
    }

    protected bool HasTransactions(Guid id) =>
        _transactionCounts.TryGetValue(id, out var count) && count > 0;

    protected bool NameExists(string name, Func<TRow, bool> inScope, Guid? exceptId = null) =>
        Items.Any(i => i.Id != exceptId && inScope(i) &&
                       string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));

    protected void Wire(TRow row)
    {
        row.NameMaxLength = NameMaxLength;
        row.StartEditCommand   = new RelayCommand(() => StartEdit(row));
        row.ConfirmEditCommand = new AsyncRelayCommand(() => ConfirmEditAsync(row));
        row.CancelEditCommand  = new RelayCommand(() => CancelEdit(row));
        row.DeleteCommand      = new AsyncRelayCommand(() => DeleteAsync(row));
        row.UnarchiveCommand   = new AsyncRelayCommand(() => UnarchiveAsync(row));
    }

    public async Task LoadAsync()
    {
        var result = await Agent.FetchAllAsync();
        if (!result.IsSuccess) return;

        var counts = await Agent.FetchTransactionCountsAsync();
        _transactionCounts = counts.IsSuccess ? counts.Value! : new Dictionary<Guid, int>();

        Items.Clear();
        Populate(result.Value!);
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void StartAdd()
    {
        NewName = string.Empty;
        ShowError(null);
        IsAdding = true;
        ResetAddForm();
    }

    [RelayCommand]
    private void CancelAdd()
    {
        IsAdding = false;
        NewName  = string.Empty;
        ShowError(null);
        ResetAddForm();
    }

    /// <summary>Drops an unfinished add form and any rows still being edited, and clears the error message.</summary>
    public void DiscardUnsavedChanges()
    {
        foreach (var row in Items.Where(r => r.IsEditing))
            CancelEdit(row);

        CancelAdd();
    }

    private bool CanConfirmAdd() => !string.IsNullOrWhiteSpace(NewName);

    [RelayCommand(CanExecute = nameof(CanConfirmAdd))]
    private async Task ConfirmAddAsync()
    {
        var trimmed = FieldLimit.Cut(NewName.Trim(), NameMaxLength);

        var validationError = ValidateNew(trimmed);
        if (validationError is not null)
        {
            ShowError(validationError, this);
            return;
        }

        ShowError(null);
        var result = await Agent.AddAsync(CreateModel(trimmed));
        if (!result.IsSuccess)
        {
            ShowError($"Failed to add {ItemNoun}.", this);
            return;
        }

        IsAdding = false;
        NewName  = string.Empty;
        ResetAddForm();
        await LoadAsync();
    }

    [RelayCommand]
    private void Close() => onClose();

    private async Task ConfirmEditAsync(TRow row)
    {
        var trimmed = row.PendingName.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            CancelEdit(row);
            return;
        }

        trimmed = FieldLimit.Cut(trimmed, NameMaxLength);
        var validationError = ValidateEdit(row, trimmed);
        if (validationError is not null)
        {
            ShowError(validationError, row);
            return;
        }

        ShowError(null);
        var result = await Agent.UpdateAsync(CreateEditedModel(row, trimmed));
        if (!result.IsSuccess)
        {
            ShowError(result.Error is InvalidOperationException
                ? result.Error.Message
                : $"Failed to update {ItemNoun}.", row);
            return;
        }

        row.Name      = trimmed;
        row.IsEditing = false;
        await LoadAsync();
    }

    private async Task DeleteAsync(TRow row)
    {
        ShowError(null);
        var result = await Agent.DeleteAsync(ToModel(row));
        if (!result.IsSuccess)
        {
            ShowError(result.Error!.Message);
            return;
        }
        await LoadAsync();
    }

    private async Task UnarchiveAsync(TRow row)
    {
        ShowError(null);
        var result = await Agent.UnarchiveAsync(ToModel(row));
        if (!result.IsSuccess)
        {
            ShowError(result.Error!.Message);
            return;
        }
        await LoadAsync();
    }
}
