using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class AccountRowViewModel : ViewModelBase
{
    public required Guid    Id             { get; init; }
    public required string  Name           { get; init; }
    public required string  CurrencyCode   { get; init; }
    public required decimal InitialBalance { get; init; }

    [ObservableProperty]
    public partial decimal Balance { get; set; }

    /// <summary>The account whose transactions are shown: its row is highlighted in the sidebar.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }
    public string? Color      { get; init; }
    public string? Icon       { get; init; }
    public bool    IsHidden   { get; init; }
    public bool    IsArchived { get; init; }
    public int     SortOrder  { get; init; }
    public Guid?   GroupId    { get; init; }

    /// <summary>Opens the new-transaction dialog for this account; null for archived accounts.</summary>
    public ICommand? AddTransactionCommand { get; set; }
    /// <summary>Starts the import of transactions from a JSON file into this account; null for archived accounts.</summary>
    public ICommand? ImportTransactionsCommand { get; set; }
    public ICommand? EditCommand      { get; set; }
    public ICommand? DeleteCommand    { get; set; }
    public ICommand? HideCommand      { get; set; }
    public ICommand? UnhideCommand    { get; set; }
    public ICommand? ArchiveCommand   { get; set; }
    public ICommand? UnarchiveCommand { get; set; }

    private static readonly HashSet<string> PredefinedIcons = ["card", "house", "person", "apps"];
    public bool IconIsNone   => Icon is null;
    public bool IconIsEmoji  => Icon is not null && !PredefinedIcons.Contains(Icon);
    public bool IconIsCard   => Icon == "card";
    public bool IconIsHouse  => Icon == "house";
    public bool IconIsPerson => Icon == "person";
    public bool IconIsApps   => Icon == "apps";

    public string  IconBackground     => Color is null ? "#262632" : "#80" + Color.TrimStart('#');
    public string  IconColor          => Color is null ? "#6A6A80" : "#CCFFFFFF";
    public string  CurrencyForeground => Color is null ? "#5A5A6E" : "#80" + Color.TrimStart('#');
    public string? RowBackgroundColor => Color is null ? null : "#10" + Color.TrimStart('#');
}
