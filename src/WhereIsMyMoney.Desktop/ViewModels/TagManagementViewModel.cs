using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public class TagManagementViewModel(ITagAgent tagAgent, Action onClose)
    : ArchivableListViewModel<Tag, ArchivableRowViewModel>(tagAgent, onClose)
{
    private const string DuplicateMessage = "A tag with this name already exists.";

    public override string Title => "Tags";
    protected override string ItemNoun => "tag";
    protected override int? MaxNameLength => Tag.MaxNameLength;

    protected override void Populate(IReadOnlyList<Tag> all)
    {
        foreach (var tag in all.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
        {
            var row = new ArchivableRowViewModel
            {
                Id               = tag.Id,
                Name             = tag.Name,
                PendingName      = tag.Name,
                IsArchived       = tag.IsArchived,
                ArchivesOnDelete = HasTransactions(tag.Id),
            };
            Wire(row);
            Items.Add(row);
        }
    }

    protected override string? ValidateNew(string name) =>
        NameExists(name, _ => true) ? DuplicateMessage : null;

    protected override string? ValidateEdit(ArchivableRowViewModel row, string name) =>
        NameExists(name, _ => true, row.Id) ? DuplicateMessage : null;

    protected override Tag CreateModel(string name) => new()
    {
        Id   = Guid.CreateVersion7(),
        Name = name,
    };

    protected override Tag CreateEditedModel(ArchivableRowViewModel row, string name) =>
        ToModel(row) with { Name = name };

    protected override Tag ToModel(ArchivableRowViewModel row) => new()
    {
        Id         = row.Id,
        Name       = row.Name,
        IsArchived = row.IsArchived,
    };
}
