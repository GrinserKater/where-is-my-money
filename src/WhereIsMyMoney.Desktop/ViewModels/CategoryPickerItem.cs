namespace WhereIsMyMoney.Desktop.ViewModels;

public sealed record CategoryPickerItem(Guid Id, string Name, string? ParentName, bool IsArchived = false)
{
    public override string ToString() => Name;
}
