using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.ViewModels;

/// <summary>What a section of the list of accounts is: a group, the accounts without a group, the hidden ones, or the archived ones.</summary>
public enum AccountSectionKind
{
    Group,
    Ungrouped,
    Hidden,
    Archived,
}

/// <summary>A section of the list of accounts: a title and the accounts under it, which can be folded.</summary>
public sealed partial class AccountSectionViewModel : ObservableObject
{
    public const string EmptyGroupText = "No accounts yet";

    public AccountSectionViewModel(string key, AccountSectionKind kind, string title, IReadOnlyList<AccountListItem> accounts, bool isExpanded)
    {
        Key        = key;
        Kind       = kind;
        Title      = title;
        Accounts   = accounts;
        IsExpanded = isExpanded;
    }

    /// <summary>What names the section between two readings of the list, so that it stays folded or unfolded: the group, or the kind.</summary>
    public string Key { get; }

    public AccountSectionKind Kind { get; }

    public string Title { get; }

    public IReadOnlyList<AccountListItem> Accounts { get; }

    /// <summary>A group that has no account says so; the other sections exist only when they have accounts.</summary>
    public bool IsEmptyGroup => Kind == AccountSectionKind.Group && Accounts.Count == 0;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;
}
