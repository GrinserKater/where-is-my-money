using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>An entry of the list of the currencies in the filters of the reports: a checkbox with the code and the name of a currency.</summary>
public sealed partial class CurrencyFilterItem : ObservableObject
{
    private readonly ReportFilters _owner;

    internal CurrencyFilterItem(ReportFilters owner, CurrencyChoice currency)
    {
        _owner = owner;
        Code   = currency.Code;
        Name   = currency.Name;
    }

    public string Code { get; }

    public string Name { get; }

    /// <summary>What the list shows: "EUR · Euro", or the code alone when the name is not known.</summary>
    public string Display => string.IsNullOrEmpty(Name) ? Code : $"{Code} · {Name}";

    /// <summary>The search of the currencies leaves this one in the list.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; }

    /// <summary>The reports count the transactions of the accounts in this currency.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => _owner.ItemChanged();
}
