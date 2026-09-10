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

    [ObservableProperty]
    public partial string? Error { get; set; }

    public ObservableCollection<AccountGroupViewModel> Groups { get; } = [];

    [RelayCommand]
    private void OpenAddAccount()
    {
        ActiveOverlay = new AddEditAccountViewModel(
            _accountAgent,
            OnOverlayClosed,
            Groups.Where(g => g.Id != Guid.Empty).ToList(),
            _availableCurrencies);
    }

    [RelayCommand]
    private void CloseOverlay() => ActiveOverlay = null;

    [RelayCommand]
    private void ToggleNetWealthVisibility() => IsNetWealthVisible = !IsNetWealthVisible;

    [RelayCommand]
    private void SelectAccount(AccountRowViewModel account) => SelectedAccount = account;

    [RelayCommand]
    private async Task DeleteAccountAsync(AccountRowViewModel accountRow)
    {
        Error = null;
        var result = await _accountAgent.DeleteAccountAsync(new Account
        {
            Id = accountRow.Id,
            Name = accountRow.Name,
            Currency = new Currency { Code = accountRow.CurrencyCode },
            InitialBalance = accountRow.Balance,
            Color = accountRow.Color,
            Icon = accountRow.Icon,
            IsHidden = accountRow.IsHidden,
        });
        if (result.IsSuccess)
            await LoadAsync();
        else
            Error = "Failed to delete account. Please try again.";
    }

    [RelayCommand]
    private async Task OpenEditAccountAsync(AccountRowViewModel accountRow)
    {
        Error = null;
        var result = await _accountAgent.FetchAccountByIdAsync(accountRow.Id);
        if (!result.IsSuccess || result.Value is null) return;

        ActiveOverlay = new AddEditAccountViewModel(
            _accountAgent,
            OnOverlayClosed,
            Groups.Where(g => g.Id != Guid.Empty).ToList(),
            _availableCurrencies,
            result.Value);
    }

    private void OnOverlayClosed()
    {
        ActiveOverlay = null;
        _ = LoadAsync();
    }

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
                var row = new AccountRowViewModel
                {
                    Id = account.Id,
                    Name = account.Name,
                    CurrencyCode = account.Currency.Code,
                    Balance = account.InitialBalance,
                    Icon = account.Icon,
                    Color = account.Color,
                    IsHidden = account.IsHidden,
                };
                row.EditCommand = new RelayCommand(() => OpenEditAccountCommand.Execute(row));
                row.DeleteCommand = new RelayCommand(() => DeleteAccountCommand.Execute(row));
                groupVm.Accounts.Add(row);
            }

            Groups.Add(groupVm);
        }

        NetWealth = accountsResult.Value!.Sum(a => a.InitialBalance);
    }
}
