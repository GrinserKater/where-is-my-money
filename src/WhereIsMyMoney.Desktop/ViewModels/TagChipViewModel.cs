using System.Windows.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>One tag of the transaction, shown as a chip with a remove button.</summary>
public sealed class TagChipViewModel(Guid id, string name, bool isArchived, bool isNew)
{
    public Guid   Id         { get; } = id;
    public string Name       { get; } = name;
    public bool   IsArchived { get; } = isArchived;

    /// <summary>True for a tag typed by the user that is created when the transaction is saved.</summary>
    public bool IsNew { get; private set; } = isNew;

    /// <summary>Called once the tag has been saved to the tag list.</summary>
    public void MarkCreated() => IsNew = false;

    public string TextColor => IsArchived ? "#5A5A6E" : "#F0F0F5";

    public ICommand? RemoveCommand { get; set; }
}
