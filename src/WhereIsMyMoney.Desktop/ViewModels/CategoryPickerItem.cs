namespace WhereIsMyMoney.Desktop.ViewModels;

public sealed record CategoryPickerItem(Guid Id, string Name, string? ParentName)
{
    public override string ToString() => Name;
}
