using System.Collections;
using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>
/// State of a field that suggests entries from a list while the user types (category, payee, payer).
/// The user may pick an entry or type a new name; resolving the typed name is up to the owner of the field.
/// </summary>
public sealed partial class SuggestionFieldViewModel<TItem> : ObservableObject, ISuggestionFieldViewModel
    where TItem : class, ISuggestionItem
{
    private IReadOnlyList<TItem> _all = [];
    private HashSet<string> _archivedNames = new(StringComparer.OrdinalIgnoreCase);
    private bool _filteringInProgress;

    /// <summary>The entries currently offered (filtered by what was typed).</summary>
    public ObservableCollection<TItem> Items { get; } = [];

    IEnumerable ISuggestionFieldViewModel.Items => Items;

    /// <summary>True while arrow keys move the highlight; the list must not be filtered then.</summary>
    public bool IsKeyboardNavigating { get; set; }

    [ObservableProperty]
    public partial bool IsDropDownOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    public partial TItem? SelectedItem { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    [NotifyPropertyChangedFor(nameof(IsTextArchived))]
    public partial string Text { get; set; } = string.Empty;

    object? ISuggestionFieldViewModel.SelectedItem
    {
        get => SelectedItem;
        set => SelectedItem = value as TItem;
    }

    public bool HasInput => SelectedItem is not null || !string.IsNullOrWhiteSpace(Text);

    /// <summary>Whether the text names an archived entry that is on the list (the one kept for an edited record).</summary>
    public bool IsTextArchived =>
        _all.Any(i => i.IsArchived && string.Equals(i.Name, Text, StringComparison.OrdinalIgnoreCase));

    /// <summary>Identity of the current input, for change detection: the picked entry or the normalised typed name.</summary>
    public string? Key =>
        SelectedItem?.Id.ToString()
        ?? (string.IsNullOrWhiteSpace(Text) ? null : Text.Trim().ToLowerInvariant());

    public IRelayCommand ResetFilterCommand { get; }

    public IRelayCommand ClearCommand { get; }

    public SuggestionFieldViewModel()
    {
        ResetFilterCommand = new RelayCommand(() => Filter(string.Empty));
        ClearCommand       = new RelayCommand(Clear);
    }

    /// <summary>Replaces the whole list; <paramref name="archivedNames"/> are names of entries that are not offered.</summary>
    public void SetItems(IEnumerable<TItem> items, IEnumerable<string>? archivedNames = null)
    {
        _all           = items.ToList();
        _archivedNames = new HashSet<string>(archivedNames ?? [], StringComparer.OrdinalIgnoreCase);
        Filter(string.Empty);
    }

    /// <summary>Picks an entry and shows its name.</summary>
    public void Select(TItem? item)
    {
        SelectedItem = item;
        if (item is not null)
            Text = item.Name;
    }

    public void Clear()
    {
        SelectedItem = null;
        Text         = string.Empty;
    }

    /// <summary>The offered entry with this name (case-insensitive), if any.</summary>
    public TItem? FindByName(string name) =>
        _all.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether this name belongs to an archived entry that is not offered.</summary>
    public bool IsArchivedName(string name) => _archivedNames.Contains(name);

    partial void OnTextChanged(string value)
    {
        if (IsKeyboardNavigating) return;
        if (SelectedItem is not null && string.Equals(value, SelectedItem.Name, StringComparison.Ordinal))
            return;
        Dispatcher.UIThread.Post(() => Filter(Text));
    }

    public void Filter(string text)
    {
        if (_filteringInProgress) return;
        _filteringInProgress = true;
        try
        {
            IReadOnlyList<TItem> target = string.IsNullOrWhiteSpace(text)
                ? _all
                : _all.Where(i => i.Matches(text)).ToList();

            for (var i = Items.Count - 1; i >= 0; i--)
            {
                if (!target.Contains(Items[i]))
                    Items.RemoveAt(i);
            }

            for (var i = 0; i < target.Count; i++)
            {
                var item    = target[i];
                var current = Items.IndexOf(item);
                if (current < 0)
                    Items.Insert(i, item);
                else if (current != i)
                    Items.Move(current, i);
            }
        }
        finally
        {
            _filteringInProgress = false;
        }
    }
}
