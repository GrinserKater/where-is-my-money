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

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmAddCommand))]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsAdding { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    [ObservableProperty]
    public partial string? Error { get; set; }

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
    }

    protected bool HasTransactions(Guid id) =>
        _transactionCounts.TryGetValue(id, out var count) && count > 0;

    protected bool NameExists(string name, Func<TRow, bool> inScope, Guid? exceptId = null) =>
        Items.Any(i => i.Id != exceptId && inScope(i) &&
                       string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));

    protected void Wire(TRow row)
    {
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
        Error   = null;
        IsAdding = true;
        ResetAddForm();
    }

    [RelayCommand]
    private void CancelAdd()
    {
        IsAdding = false;
        NewName  = string.Empty;
        Error    = null;
        ResetAddForm();
    }

    /// <summary>Drops an unfinished add form and any rows still being edited, and clears the error message.</summary>
    public void DiscardUnsavedChanges()
    {
        foreach (var row in Items.Where(r => r.IsEditing))
            CancelEdit(row);

        CancelAdd();
    }

    private string? ValidateLength(string name) =>
        MaxNameLength is { } max && name.Length > max
            ? $"A {ItemNoun} name can have at most {max} characters."
            : null;

    private bool CanConfirmAdd() => !string.IsNullOrWhiteSpace(NewName);

    [RelayCommand(CanExecute = nameof(CanConfirmAdd))]
    private async Task ConfirmAddAsync()
    {
        var trimmed = NewName.Trim();

        var validationError = ValidateLength(trimmed) ?? ValidateNew(trimmed);
        if (validationError is not null)
        {
            Error = validationError;
            return;
        }

        Error = null;
        var result = await Agent.AddAsync(CreateModel(trimmed));
        if (!result.IsSuccess)
        {
            Error = $"Failed to add {ItemNoun}.";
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

        var validationError = ValidateLength(trimmed) ?? ValidateEdit(row, trimmed);
        if (validationError is not null)
        {
            Error = validationError;
            return;
        }

        Error = null;
        var result = await Agent.UpdateAsync(CreateEditedModel(row, trimmed));
        if (!result.IsSuccess)
        {
            Error = result.Error is InvalidOperationException
                ? result.Error.Message
                : $"Failed to update {ItemNoun}.";
            return;
        }

        row.Name      = trimmed;
        row.IsEditing = false;
        await LoadAsync();
    }

    private async Task DeleteAsync(TRow row)
    {
        Error = null;
        var result = await Agent.DeleteAsync(ToModel(row));
        if (!result.IsSuccess)
        {
            Error = result.Error!.Message;
            return;
        }
        await LoadAsync();
    }

    private async Task UnarchiveAsync(TRow row)
    {
        Error = null;
        var result = await Agent.UnarchiveAsync(ToModel(row));
        if (!result.IsSuccess)
        {
            Error = result.Error!.Message;
            return;
        }
        await LoadAsync();
    }
}
