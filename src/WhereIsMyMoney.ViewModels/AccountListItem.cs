using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>A line of the list of accounts: the account, with its balance and what the list shows of it.</summary>
/// <param name="Account">The account as the agent gave it.</param>
/// <param name="Balance">The current balance: the opening balance and the sum of the transactions, in the currency of the account.</param>
public sealed record AccountListItem(Account Account, decimal Balance = 0m)
{
    public Guid    Id           => Account.Id;
    public string  Name         => Account.Name;
    public string  CurrencyCode => Account.Currency.Code;

    /// <summary>The name of the group of the account; null when it has none.</summary>
    public string? GroupName    => Account.Group?.Name;

    public string? Icon         => Account.Icon;

    /// <summary>What the row shows as the icon: the emoji of the account, a symbol for a ready-made icon, or the first letter of the name.</summary>
    public string IconText => Account.Icon switch
    {
        null or "" => FirstLetter(Account.Name),
        "card"     => "💳",
        "house"    => "🏠",
        "person"   => "👤",
        "apps"     => "▦",
        var emoji  => emoji,
    };

    private static string FirstLetter(string name) =>
        string.IsNullOrWhiteSpace(name) ? "?" : System.Globalization.StringInfo.GetNextTextElement(name.Trim()).ToUpperInvariant();
    public string? Color        => Account.Color;
    public bool    IsHidden     => Account.IsHidden;
    public bool    IsArchived   => Account.IsArchived;
}
