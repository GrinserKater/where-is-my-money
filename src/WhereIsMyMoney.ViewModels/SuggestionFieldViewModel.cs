using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// A field that suggests entries from a list while the user types (a category, a payee, a payer, a tag). The user may pick an entry or
/// type a new name; what a typed name means is decided by the owner of the field. It is the field of the desktop app without the parts
/// that belong to its window: the list is filtered at once, as the text changes.
/// </summary>
public sealed partial class SuggestionFieldViewModel : ObservableObject
{
    private readonly int          _maxLength;
    private readonly List<SuggestionItem> _all = [];
    private HashSet<string>       _archivedNames = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="maxLength">How long a name may be; a longer text says so and is cut when it is stored (0 means no limit).</param>
    public SuggestionFieldViewModel(int maxLength = 0) => _maxLength = maxLength;

    /// <summary>How long a name may be (0 means no limit): the box does not take more.</summary>
    public int MaxLength => _maxLength;

    /// <summary>The entries that are offered now: those that match the text.</summary>
    public ObservableCollection<SuggestionItem> Items { get; } = [];

    /// <summary>The entry that was picked; typing anything else than its name takes it back.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    public partial SuggestionItem? SelectedItem { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    [NotifyPropertyChangedFor(nameof(IsTextArchived))]
    [NotifyPropertyChangedFor(nameof(Message))]
    public partial string Text { get; set; } = string.Empty;

    public bool HasInput => SelectedItem is not null || !string.IsNullOrWhiteSpace(Text);

    /// <summary>What the field says about its limit (null while the text is shorter).</summary>
    public string? Message => FieldLimit.Message(Text.Trim().Length, _maxLength);

    /// <summary>Whether the text names an archived entry that is on the list (the one kept for an edited transaction).</summary>
    public bool IsTextArchived =>
        _all.Any(i => i.IsArchived && string.Equals(i.Name, Text, StringComparison.OrdinalIgnoreCase));

    /// <summary>Identity of the current input, for change detection: the picked entry or the normalised typed name.</summary>
    public string? Key =>
        SelectedItem?.Id.ToString()
        ?? (string.IsNullOrWhiteSpace(Text) ? null : Text.Trim().ToLowerInvariant());

    /// <summary>Replaces the whole list; <paramref name="archivedNames"/> are the names of the archived entries, which are not offered.</summary>
    public void SetItems(IEnumerable<SuggestionItem> items, IEnumerable<string>? archivedNames = null)
    {
        _all.Clear();
        _all.AddRange(items);
        _archivedNames = new HashSet<string>(archivedNames ?? [], StringComparer.OrdinalIgnoreCase);
        Filter(SelectedItem is null ? Text : string.Empty);
    }

    /// <summary>Puts one more entry on the list (one that was just created).</summary>
    public void Add(SuggestionItem item)
    {
        _all.Add(item);
        Filter(SelectedItem is null ? Text : string.Empty);
    }

    /// <summary>Picks an entry and shows its name.</summary>
    public void Select(SuggestionItem? item)
    {
        SelectedItem = item;
        if (item is not null)
            Text = item.Name;
    }

    public void Clear()
    {
        SelectedItem = null;
        Text         = string.Empty;
        Filter(string.Empty);
    }

    /// <summary>The offered entry with this name (case-insensitive), if any.</summary>
    public SuggestionItem? FindByName(string name) =>
        _all.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether this name belongs to an archived entry that is not offered.</summary>
    public bool IsArchivedName(string name) => _archivedNames.Contains(name);

    partial void OnTextChanged(string value)
    {
        // A text that is not the name of the picked entry means that the user is typing something else.
        if (SelectedItem is not null && !string.Equals(value, SelectedItem.Name, StringComparison.Ordinal))
            SelectedItem = null;

        if (SelectedItem is null)
            Filter(value);
    }

    private void Filter(string text)
    {
        Items.Clear();
        foreach (var item in string.IsNullOrWhiteSpace(text) ? _all : _all.Where(i => i.Matches(text.Trim())))
            Items.Add(item);
    }
}
