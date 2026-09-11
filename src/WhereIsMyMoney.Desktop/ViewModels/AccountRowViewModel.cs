using System.Windows.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

public class AccountRowViewModel : ViewModelBase
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string CurrencyCode { get; init; }
    public required decimal Balance { get; init; }
    public string? Color { get; init; }
    public string? Icon { get; init; }
    public bool IsHidden { get; init; }
    public ICommand? EditCommand { get; set; }
    public ICommand? DeleteCommand { get; set; }

    private static readonly HashSet<string> PredefinedIcons = ["card", "house", "person", "apps"];
    public bool IconIsNone   => Icon is null;
    public bool IconIsEmoji  => Icon is not null && !PredefinedIcons.Contains(Icon);
    public bool IconIsCard   => Icon == "card";
    public bool IconIsHouse  => Icon == "house";
    public bool IconIsPerson => Icon == "person";
    public bool IconIsApps   => Icon == "apps";

    public string  IconBackground     => Color ?? "#262632";
    public string  CurrencyForeground => Color ?? "#5A5A6E";
    public string? RowBackgroundColor => Color is null ? null : "#20" + Color.TrimStart('#');
}
