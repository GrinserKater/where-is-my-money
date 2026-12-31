using System.Windows.Input;

namespace WhereIsMyMoney.ViewModels;

/// <summary>One tag of a transaction, shown as a chip with a button that removes it.</summary>
public sealed class TagChip(Guid id, string name, bool isArchived, bool isNew)
{
    public Guid   Id         { get; } = id;
    public string Name       { get; } = name;
    public bool   IsArchived { get; } = isArchived;

    /// <summary>True for a tag typed by the user that is created when the transaction is saved.</summary>
    public bool IsNew { get; private set; } = isNew;

    /// <summary>Called once the tag has been saved to the tag list.</summary>
    public void MarkCreated() => IsNew = false;

    public ICommand? RemoveCommand { get; set; }
}
