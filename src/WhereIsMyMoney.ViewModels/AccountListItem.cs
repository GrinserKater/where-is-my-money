namespace WhereIsMyMoney.ViewModels;

/// <summary>A line of the list of accounts: the name and the code of the currency.</summary>
public sealed record AccountListItem(string Name, string CurrencyCode);
