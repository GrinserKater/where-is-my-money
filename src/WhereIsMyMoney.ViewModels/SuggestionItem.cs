namespace WhereIsMyMoney.ViewModels;

/// <summary>An entry that a <see cref="SuggestionFieldViewModel"/> offers: a category (with the name of its parent), a counterparty or a tag.</summary>
/// <param name="ParentName">For a category that has a parent: the name of the parent.</param>
/// <param name="IsArchived">The entry is archived; it is on the list only because the edited transaction has it.</param>
public sealed record SuggestionItem(Guid Id, string Name, string? ParentName = null, bool IsArchived = false)
{
    /// <summary>The entry as the list shows it: "Parent › Child" for a category with a parent, otherwise the name.</summary>
    public string Display => TransactionRowText.CategoryPath(Name, ParentName);

    /// <summary>Whether the entry should be offered for the text typed so far.</summary>
    public bool Matches(string text) =>
        Name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (ParentName?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false);

    public override string ToString() => Name;
}
