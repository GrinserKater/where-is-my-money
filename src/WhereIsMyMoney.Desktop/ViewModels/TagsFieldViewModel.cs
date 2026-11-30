using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>
/// The tags of a transaction: chips for the tags already added plus a suggestion field for adding more.
/// A tag is added when the user commits the field (Enter or a pick from the list); a name that is not on the
/// list becomes a new tag that the owner creates when the transaction is saved.
/// </summary>
public sealed partial class TagsFieldViewModel : ObservableObject
{
    private IReadOnlyList<TagPickerItem> _activeTags    = [];
    private IReadOnlyList<string>        _archivedNames = [];

    public TagsFieldViewModel()
    {
        Input         = new SuggestionFieldViewModel<TagPickerItem>();
        CommitCommand = new RelayCommand(() => Commit());
        Input.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Input.Text)) return;
            Message = null;
            RaiseChanged();
        };
    }

    /// <summary>Where the user types a tag name and picks suggestions.</summary>
    public SuggestionFieldViewModel<TagPickerItem> Input { get; }

    public ObservableCollection<TagChipViewModel> Chips { get; } = [];

    public IRelayCommand CommitCommand { get; }

    [ObservableProperty]
    public partial string? Message { get; set; }

    public bool   IsFull       => Chips.Count >= Transaction.MaxTags;
    public bool   CanAdd       => !IsFull;
    public string CountText    => $"{Chips.Count}/{Transaction.MaxTags}";
    public string FullNote     => $"Maximum of {Transaction.MaxTags} tags.";

    /// <summary>Ids of the tags on the transaction, new ones included.</summary>
    public IReadOnlyList<Guid> TagIds => Chips.Select(c => c.Id).ToList();

    /// <summary>The chips for tags that do not exist yet.</summary>
    public IReadOnlyList<TagChipViewModel> NewChips => Chips.Where(c => c.IsNew).ToList();

    /// <summary>Identity of the whole field (chips and pending text), for change detection.</summary>
    public string Key =>
        string.Join(",", Chips.Select(c => c.Id.ToString()).Order()) + "|" + Input.Key;

    /// <summary>Raised whenever the chips or the pending text change.</summary>
    public event EventHandler? Changed;

    /// <summary>Whether text was typed that has not been added as a tag yet.</summary>
    public bool HasPendingText => !string.IsNullOrWhiteSpace(Input.Text);

    /// <summary>Fills the list of tags and the chips of the transaction (alphabetically).</summary>
    public void Load(IEnumerable<Tag> allTags, IEnumerable<Guid> transactionTagIds)
    {
        var all = allTags.ToList();
        _activeTags    = all.Where(t => !t.IsArchived).Select(t => new TagPickerItem(t.Id, t.Name)).ToList();
        _archivedNames = all.Where(t => t.IsArchived).Select(t => t.Name).ToList();

        Chips.Clear();
        var ids = transactionTagIds.ToHashSet();
        foreach (var tag in all.Where(t => ids.Contains(t.Id)).OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase))
            AddChipCore(new TagChipViewModel(tag.Id, tag.Name, tag.IsArchived, isNew: false));

        RefreshSuggestions();
        RaiseCountChanged();
        RaiseChanged();
    }

    /// <summary>
    /// Adds what the user typed or picked as a tag. Returns false (with <see cref="Message"/> set and the text
    /// left in place) when it cannot be added; returns true when it was added or there was nothing to add.
    /// </summary>
    public bool Commit()
    {
        Message = null;

        if (Input.SelectedItem is { } picked
            && string.Equals(Input.Text, picked.Name, StringComparison.Ordinal))
            return Add(picked.Id, picked.Name);

        // The field does not let the text get longer than the limit; a longer one (set in code) is cut, as in every limited field.
        var text = FieldLimit.Cut(Input.Text.Trim(), Tag.MaxNameLength);
        if (text.Length == 0) return true;

        if (Chips.Any(c => string.Equals(c.Name, text, StringComparison.OrdinalIgnoreCase)))
            return Fail("This tag is already added.");
        if (IsFull)
            return Fail($"A transaction can have at most {Transaction.MaxTags} tags.");

        var existing = _activeTags.FirstOrDefault(t => string.Equals(t.Name, text, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return Add(existing.Id, existing.Name);

        if (Input.IsArchivedName(text))
            return Fail($"A tag named \"{text}\" is archived. Restore it in Tags first.");

        return AddNew(text);
    }

    /// <summary>Closes the suggestion list; returns whether it was open.</summary>
    public bool CloseSuggestions()
    {
        var wasOpen = Input.IsDropDownOpen;
        Input.IsDropDownOpen = false;
        return wasOpen;
    }

    private bool Add(Guid id, string name)
    {
        if (IsFull)
            return Fail($"A transaction can have at most {Transaction.MaxTags} tags.");

        AddChipCore(new TagChipViewModel(id, name, isArchived: false, isNew: false));
        AfterChipsChanged();
        return true;
    }

    private bool AddNew(string name)
    {
        AddChipCore(new TagChipViewModel(Guid.CreateVersion7(), name, isArchived: false, isNew: true));
        AfterChipsChanged();
        return true;
    }

    private bool Fail(string message)
    {
        Message = message;
        return false;
    }

    private void AddChipCore(TagChipViewModel chip)
    {
        chip.RemoveCommand = new RelayCommand(() => Remove(chip));
        Chips.Add(chip);
    }

    private void Remove(TagChipViewModel chip)
    {
        Chips.Remove(chip);
        Message = null;
        RefreshSuggestions();
        RaiseCountChanged();
        RaiseChanged();
    }

    private void AfterChipsChanged()
    {
        Input.Clear();
        Input.IsDropDownOpen = false;
        Message = null;
        RefreshSuggestions();
        RaiseCountChanged();
        RaiseChanged();
    }

    private void RefreshSuggestions()
    {
        var added = Chips.Select(c => c.Id).ToHashSet();
        Input.SetItems(_activeTags.Where(t => !added.Contains(t.Id)), _archivedNames);
    }

    private void RaiseCountChanged()
    {
        OnPropertyChanged(nameof(IsFull));
        OnPropertyChanged(nameof(CanAdd));
        OnPropertyChanged(nameof(CountText));
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
