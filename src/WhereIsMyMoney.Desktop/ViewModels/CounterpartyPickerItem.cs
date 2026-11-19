namespace WhereIsMyMoney.Desktop.ViewModels;

public sealed record CounterpartyPickerItem(Guid Id, string Name, bool IsArchived = false) : ISuggestionItem
{
    public bool Matches(string text) => Name.Contains(text, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Name;
}
