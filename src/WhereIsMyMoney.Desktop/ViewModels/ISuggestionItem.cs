namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>An entry offered by a <see cref="SuggestionFieldViewModel{TItem}"/>. ToString() must return the display name.</summary>
public interface ISuggestionItem
{
    Guid   Id         { get; }
    string Name       { get; }
    bool   IsArchived { get; }

    /// <summary>Whether the entry should be offered for the text typed so far.</summary>
    bool Matches(string text);
}
