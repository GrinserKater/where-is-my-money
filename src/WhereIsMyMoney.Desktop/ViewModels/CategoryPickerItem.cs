namespace WhereIsMyMoney.Desktop.ViewModels;

public sealed record CategoryPickerItem(Guid Id, string Name, string? ParentName, bool IsArchived = false) : ISuggestionItem
{
    public bool Matches(string text) =>
        Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (ParentName?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);

    public override string ToString() => Name;
}
