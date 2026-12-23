namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>A currency that the filters of the reports offer: one that has at least one account. The name may be empty when it is not known.</summary>
public sealed record CurrencyChoice(string Code, string Name);
