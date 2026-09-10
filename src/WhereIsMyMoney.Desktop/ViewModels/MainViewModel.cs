using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class MainViewModel(IAccountAgent accountAgent, ICurrencyAgent currencyAgent) : ViewModelBase
{
    private readonly IAccountAgent _accountAgent = accountAgent;
    private readonly ICurrencyAgent _currencyAgent = currencyAgent;
    private IReadOnlyList<Currency> _availableCurrencies = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverlayVisible))]
    public partial ViewModelBase? ActiveOverlay { get; set; }

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    [ObservableProperty]
    public partial AccountRowViewModel? SelectedAccount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NetWealthDisplay))]
    public partial decimal NetWealth { get; set; }

    [ObservableProperty]
    public partial bool IsNetWealthVisible { get; set; } = true;

    public string NetWealthDisplay => $"{NetWealth:N2}";
    public bool IsOverlayVisible => ActiveOverlay is not null;

    public ObservableCollection<AccountGroupViewModel> Groups { get; } = [];

    [RelayCommand]
    private void OpenAddAccount()
    {
        ActiveOverlay = new AddEditAccountViewModel(
            _accountAgent,
            OnOverlayClosed,
            Groups.ToList(),
            _availableCurrencies);
    }

    [RelayCommand]
    private void CloseOverlay() => ActiveOverlay = null;

    [RelayCommand]
    private void ToggleNetWealthVisibility() => IsNetWealthVisible = !IsNetWealthVisible;

    [RelayCommand]
    private void SelectAccount(AccountRowViewModel account) => SelectedAccount = account;

    private void OnOverlayClosed() => ActiveOverlay = null;

    public async Task LoadAsync()
    {
        var accountsResult = await _accountAgent.FetchAllAccountsAsync();
        var currenciesResult = await _currencyAgent.FetchAllCurrenciesAsync();

        if (currenciesResult.IsSuccess)
            _availableCurrencies = currenciesResult.Value!;

        if (!accountsResult.IsSuccess) return;

        Groups.Clear();

        foreach (var grouping in accountsResult.Value!.GroupBy(a => a.Group?.Id))
        {
            var first = grouping.First();
            var groupVm = new AccountGroupViewModel
            {
                Id = first.Group?.Id ?? Guid.Empty,
                Name = first.Group?.Name ?? "Ungrouped",
            };

            foreach (var account in grouping)
            {
                groupVm.Accounts.Add(new AccountRowViewModel
                {
                    Id = account.Id,
                    Name = account.Name,
                    CurrencyCode = account.Currency.Code,
                    Balance = account.InitialBalance,
                    Icon = account.Icon,
                    Color = account.Color,
                    IsHidden = account.IsHidden,
                });
            }

            Groups.Add(groupVm);
        }

        NetWealth = accountsResult.Value!.Sum(a => a.InitialBalance);
    }
}
