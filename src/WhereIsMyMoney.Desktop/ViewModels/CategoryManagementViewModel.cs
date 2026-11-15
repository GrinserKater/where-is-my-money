using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class CategoryManagementViewModel : ViewModelBase
{
    private readonly ICategoryAgent _categoryAgent;
    private readonly Action         _onClose;

    private IReadOnlyDictionary<Guid, int> _transactionCounts          = new Dictionary<Guid, int>();
    private HashSet<Guid>                  _parentsWithArchivedChildren = [];
    private HashSet<Guid>                  _parentsWithChildren         = [];

    public ObservableCollection<CategoryRowViewModel> Categories { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmAddCommand))]
    public partial string NewName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial CategoryRowViewModel? SelectedNewParent { get; set; }

    [ObservableProperty]
    public partial bool IsAdding { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; } = true;

    [ObservableProperty]
    public partial string? Error { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<CategoryRowViewModel> AvailableParents { get; set; } = [];

    public CategoryManagementViewModel(ICategoryAgent categoryAgent, Action onClose)
    {
        _categoryAgent = categoryAgent;
        _onClose       = onClose;
    }

    [RelayCommand]
    private void StartAdd()
    {
        NewName          = string.Empty;
        SelectedNewParent = null;
        Error            = null;
        IsAdding         = true;
    }

    [RelayCommand]
    private void CancelAdd()
    {
        IsAdding          = false;
        NewName           = string.Empty;
        SelectedNewParent = null;
        Error             = null;
    }

    [RelayCommand]
    private void ClearParent() => SelectedNewParent = null;

    private bool CanConfirmAdd() => !string.IsNullOrWhiteSpace(NewName);

    [RelayCommand(CanExecute = nameof(CanConfirmAdd))]
    private async Task ConfirmAddAsync()
    {
        var trimmed  = NewName.Trim();
        var parentId = SelectedNewParent?.Id;

        if (Categories.Any(c => c.ParentId == parentId &&
                                string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            Error = "A category with this name already exists at this level.";
            return;
        }
        if (SelectedNewParent is not null &&
            string.Equals(SelectedNewParent.Name, trimmed, StringComparison.OrdinalIgnoreCase))
        {
            Error = "A subcategory cannot have the same name as its parent.";
            return;
        }

        Error = null;
        var category = new Category
        {
            Id       = Guid.CreateVersion7(),
            Name     = trimmed,
            ParentId = parentId,
        };
        var result = await _categoryAgent.AddAsync(category);
        if (!result.IsSuccess)
        {
            Error = "Failed to add category.";
            return;
        }
        IsAdding          = false;
        NewName           = string.Empty;
        SelectedNewParent = null;
        await LoadAsync();
    }

    [RelayCommand]
    private void Close() => _onClose();

    public async Task LoadAsync()
    {
        var result = await _categoryAgent.FetchAllAsync();
        if (!result.IsSuccess) return;

        var all      = result.Value!;

        var countsResult = await _categoryAgent.FetchTransactionCountsAsync();
        _transactionCounts = countsResult.IsSuccess ? countsResult.Value! : new Dictionary<Guid, int>();
        _parentsWithArchivedChildren = all
            .Where(c => c.IsArchived && c.ParentId.HasValue)
            .Select(c => c.ParentId!.Value)
            .ToHashSet();
        _parentsWithChildren = all
            .Where(c => c.ParentId.HasValue)
            .Select(c => c.ParentId!.Value)
            .ToHashSet();

        var roots   = all.Where(c => c.ParentId == null).OrderBy(c => c.Name).ToList();
        var children = all.Where(c => c.ParentId != null).ToLookup(c => c.ParentId!.Value);
        var rootIds  = roots.Select(r => r.Id).ToHashSet();

        Categories.Clear();

        foreach (var root in roots)
        {
            Categories.Add(BuildRow(root, parentName: null));
            foreach (var child in children[root.Id].OrderBy(c => c.Name))
                Categories.Add(BuildRow(child, root.Name));
        }

        foreach (var orphan in all.Where(c => c.ParentId.HasValue && !rootIds.Contains(c.ParentId.Value)).OrderBy(c => c.Name))
            Categories.Add(BuildRow(orphan, parentName: null));

        AvailableParents = Categories.Where(r => !r.IsChild && !r.IsArchived).ToList();
        foreach (var row in Categories)
            row.EditParents = AvailableParents.Where(p => p.Id != row.Id).ToList();
        IsEmpty          = Categories.Count == 0;
    }

    private CategoryRowViewModel BuildRow(Category category, string? parentName)
    {
        var row = new CategoryRowViewModel
        {
            Id         = category.Id,
            ParentId   = category.ParentId,
            Name       = category.Name,
            ParentName = parentName,
            PendingName = category.Name,
            IsArchived = category.IsArchived,
            CanChangeParent = !_parentsWithChildren.Contains(category.Id),
            ArchivesOnDelete = (_transactionCounts.TryGetValue(category.Id, out var txCount) && txCount > 0)
                               || _parentsWithArchivedChildren.Contains(category.Id),
        };
        row.StartEditCommand   = new RelayCommand(() => StartEdit(row));
        row.ConfirmEditCommand = new AsyncRelayCommand(() => ConfirmEditAsync(row));
        row.CancelEditCommand  = new RelayCommand(() => CancelEdit(row));
        row.DeleteCommand      = new AsyncRelayCommand(() => DeleteAsync(row));
        row.UnarchiveCommand   = new AsyncRelayCommand(() => UnarchiveAsync(row));
        return row;
    }

    private static void StartEdit(CategoryRowViewModel row)
    {
        row.PendingName   = row.Name;
        row.PendingParent = row.EditParents.FirstOrDefault(p => p.Id == row.ParentId);
        row.IsEditing     = true;
    }

    private async Task ConfirmEditAsync(CategoryRowViewModel row)
    {
        var trimmed = row.PendingName.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            CancelEdit(row);
            return;
        }

        var newParent = row.CanChangeParent ? row.PendingParent : null;
        var parentId  = row.CanChangeParent ? newParent?.Id : row.ParentId;

        if (Categories.Any(c => c.Id != row.Id && c.ParentId == parentId &&
                                string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase)))
        {
            Error = "A category with this name already exists at this level.";
            return;
        }
        if (newParent is not null &&
            string.Equals(newParent.Name, trimmed, StringComparison.OrdinalIgnoreCase))
        {
            Error = "A subcategory cannot have the same name as its parent.";
            return;
        }

        Error = null;
        var category = new Category { Id = row.Id, Name = trimmed, ParentId = parentId, IsArchived = row.IsArchived };
        var result   = await _categoryAgent.UpdateAsync(category);
        if (!result.IsSuccess)
        {
            Error = result.Error is InvalidOperationException
                ? result.Error.Message
                : "Failed to update category.";
            return;
        }
        row.Name      = trimmed;
        row.IsEditing = false;
        await LoadAsync();
    }

    private static void CancelEdit(CategoryRowViewModel row)
    {
        row.PendingName   = row.Name;
        row.PendingParent = null;
        row.IsEditing     = false;
    }

    private async Task DeleteAsync(CategoryRowViewModel row)
    {
        Error = null;
        var category = new Category { Id = row.Id, Name = row.Name, ParentId = row.ParentId, IsArchived = row.IsArchived };
        var result   = await _categoryAgent.DeleteAsync(category);
        if (!result.IsSuccess)
        {
            Error = result.Error!.Message;
            return;
        }
        await LoadAsync();
    }

    private async Task UnarchiveAsync(CategoryRowViewModel row)
    {
        Error = null;
        var category = new Category { Id = row.Id, Name = row.Name, ParentId = row.ParentId, IsArchived = true };
        var result   = await _categoryAgent.UnarchiveAsync(category);
        if (!result.IsSuccess)
        {
            Error = result.Error!.Message;
            return;
        }
        await LoadAsync();
    }
}
