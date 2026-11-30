using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public class CounterpartyManagementViewModel(ICounterpartyAgent counterpartyAgent, CounterpartyKind kind, Action onClose)
    : ArchivableListViewModel<Counterparty, ArchivableRowViewModel>(counterpartyAgent, onClose)
{
    public CounterpartyKind Kind => kind;

    public override string Title => kind == CounterpartyKind.Payee ? "Payees" : "Payers";
    protected override string ItemNoun => kind == CounterpartyKind.Payee ? "payee" : "payer";
    protected override int? MaxNameLength => Counterparty.MaxNameLength;

    protected override void Populate(IReadOnlyList<Counterparty> all)
    {
        foreach (var counterparty in all.Where(c => c.Kind == kind).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            var row = new ArchivableRowViewModel
            {
                Id               = counterparty.Id,
                Name             = counterparty.Name,
                PendingName      = counterparty.Name,
                IsArchived       = counterparty.IsArchived,
                ArchivesOnDelete = HasTransactions(counterparty.Id),
            };
            Wire(row);
            Items.Add(row);
        }
    }

    protected override string? ValidateNew(string name) =>
        NameExists(name, _ => true) ? $"A {ItemNoun} with this name already exists." : null;

    protected override string? ValidateEdit(ArchivableRowViewModel row, string name) =>
        NameExists(name, _ => true, row.Id) ? $"A {ItemNoun} with this name already exists." : null;

    protected override Counterparty CreateModel(string name) => new()
    {
        Id   = Guid.CreateVersion7(),
        Name = name,
        Kind = kind,
    };

    protected override Counterparty CreateEditedModel(ArchivableRowViewModel row, string name) =>
        ToModel(row) with { Name = name };

    protected override Counterparty ToModel(ArchivableRowViewModel row) => new()
    {
        Id         = row.Id,
        Name       = row.Name,
        Kind       = kind,
        IsArchived = row.IsArchived,
    };
}
