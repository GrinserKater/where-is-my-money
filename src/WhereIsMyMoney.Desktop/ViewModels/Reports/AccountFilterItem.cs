using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>An entry of the list of the accounts in the filters of the reports: a checkbox with the name and the currency of an account.</summary>
public sealed partial class AccountFilterItem : ObservableObject
{
    private readonly ReportFilters _owner;

    internal AccountFilterItem(ReportFilters owner, AccountChoice account)
    {
        _owner       = owner;
        Id           = account.Id;
        Name         = account.Name;
        CurrencyCode = account.CurrencyCode;
        Mark         = account.IsHidden ? "hidden" : account.IsArchived ? "archived" : null;
    }

    public Guid Id { get; }

    public string Name { get; }

    public string CurrencyCode { get; }

    /// <summary>"hidden" or "archived", as the sidebar sorts the account (hidden first); null for an ordinary account.</summary>
    public string? Mark { get; }

    /// <summary>The search of the accounts leaves this one in the list.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; set; }

    /// <summary>The reports count the transactions of this account.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => _owner.ItemChanged();
}
