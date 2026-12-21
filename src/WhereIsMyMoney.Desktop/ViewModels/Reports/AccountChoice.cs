namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>An account that the filters of the reports offer, as the sidebar knows it.</summary>
public sealed record AccountChoice(Guid Id, string Name, string CurrencyCode, bool IsHidden = false, bool IsArchived = false);
