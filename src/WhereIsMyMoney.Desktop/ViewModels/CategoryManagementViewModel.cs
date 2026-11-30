using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class CategoryManagementViewModel(ICategoryAgent categoryAgent, Action onClose)
    : ArchivableListViewModel<Category, CategoryRowViewModel>(categoryAgent, onClose)
{
    private HashSet<Guid> _parentsWithArchivedChildren = [];
    private HashSet<Guid> _parentsWithChildren         = [];

    public override string Title => "Categories";
    protected override string ItemNoun => "category";
    protected override int? MaxNameLength => Category.MaxNameLength;

    [ObservableProperty]
    public partial CategoryRowViewModel? SelectedNewParent { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<CategoryRowViewModel> AvailableParents { get; set; } = [];

    [RelayCommand]
    private void ClearParent() => SelectedNewParent = null;

    protected override void ResetAddForm() => SelectedNewParent = null;

    protected override void Populate(IReadOnlyList<Category> all)
    {
        _parentsWithArchivedChildren = all
            .Where(c => c.IsArchived && c.ParentId.HasValue)
            .Select(c => c.ParentId!.Value)
            .ToHashSet();
        _parentsWithChildren = all
            .Where(c => c.ParentId.HasValue)
            .Select(c => c.ParentId!.Value)
            .ToHashSet();

        var roots    = all.Where(c => c.ParentId == null).OrderBy(c => c.Name).ToList();
        var children = all.Where(c => c.ParentId != null).ToLookup(c => c.ParentId!.Value);
        var rootIds  = roots.Select(r => r.Id).ToHashSet();

        foreach (var root in roots)
        {
            Items.Add(BuildRow(root, parentName: null));
            foreach (var child in children[root.Id].OrderBy(c => c.Name))
                Items.Add(BuildRow(child, root.Name));
        }

        foreach (var orphan in all.Where(c => c.ParentId.HasValue && !rootIds.Contains(c.ParentId.Value)).OrderBy(c => c.Name))
            Items.Add(BuildRow(orphan, parentName: null));

        AvailableParents = Items.Where(r => !r.IsChild && !r.IsArchived).ToList();
        foreach (var row in Items)
            row.EditParents = AvailableParents.Where(p => p.Id != row.Id).ToList();
    }

    private CategoryRowViewModel BuildRow(Category category, string? parentName)
    {
        var row = new CategoryRowViewModel
        {
            Id               = category.Id,
            ParentId         = category.ParentId,
            Name             = category.Name,
            ParentName       = parentName,
            PendingName      = category.Name,
            IsArchived       = category.IsArchived,
            CanChangeParent  = !_parentsWithChildren.Contains(category.Id),
            ArchivesOnDelete = HasTransactions(category.Id) || _parentsWithArchivedChildren.Contains(category.Id),
        };
        Wire(row);
        return row;
    }

    protected override void StartEdit(CategoryRowViewModel row)
    {
        row.PendingParent = row.EditParents.FirstOrDefault(p => p.Id == row.ParentId);
        base.StartEdit(row);
    }

    protected override void CancelEdit(CategoryRowViewModel row)
    {
        row.PendingParent = null;
        base.CancelEdit(row);
    }

    private static (CategoryRowViewModel? NewParent, Guid? ParentId) ResolveParent(CategoryRowViewModel row)
    {
        var newParent = row.CanChangeParent ? row.PendingParent : null;
        return (newParent, row.CanChangeParent ? newParent?.Id : row.ParentId);
    }

    protected override string? ValidateNew(string name)
    {
        var parent = SelectedNewParent;
        if (NameExists(name, c => c.ParentId == parent?.Id))
            return "A category with this name already exists at this level.";
        if (parent is not null && string.Equals(parent.Name, name, StringComparison.OrdinalIgnoreCase))
            return "A subcategory cannot have the same name as its parent.";
        return null;
    }

    protected override string? ValidateEdit(CategoryRowViewModel row, string name)
    {
        var (newParent, parentId) = ResolveParent(row);
        if (NameExists(name, c => c.ParentId == parentId, row.Id))
            return "A category with this name already exists at this level.";
        if (newParent is not null && string.Equals(newParent.Name, name, StringComparison.OrdinalIgnoreCase))
            return "A subcategory cannot have the same name as its parent.";
        return null;
    }

    protected override Category CreateModel(string name) => new()
    {
        Id       = Guid.CreateVersion7(),
        Name     = name,
        ParentId = SelectedNewParent?.Id,
    };

    protected override Category CreateEditedModel(CategoryRowViewModel row, string name) => new()
    {
        Id         = row.Id,
        Name       = name,
        ParentId   = ResolveParent(row).ParentId,
        IsArchived = row.IsArchived,
    };

    protected override Category ToModel(CategoryRowViewModel row) => new()
    {
        Id         = row.Id,
        Name       = row.Name,
        ParentId   = row.ParentId,
        IsArchived = row.IsArchived,
    };
}
