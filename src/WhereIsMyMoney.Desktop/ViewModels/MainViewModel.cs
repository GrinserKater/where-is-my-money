using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class MainViewModel(
    IAccountAgent accountAgent,
    IAccountGroupAgent groupAgent,
    ICurrencyAgent currencyAgent) : ViewModelBase
{
    private readonly IAccountAgent      _accountAgent = accountAgent;
    private readonly IAccountGroupAgent _groupAgent   = groupAgent;
    private readonly ICurrencyAgent     _currencyAgent = currencyAgent;

    private IReadOnlyList<Currency>     _availableCurrencies = [];
    private IReadOnlyList<AccountGroup> _availableGroups     = [];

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotAddingGroup))]
    public partial bool IsAddingGroup { get; set; }

    [ObservableProperty]
    public partial string NewGroupName { get; set; } = string.Empty;

    public bool IsNotAddingGroup => !IsAddingGroup;

    public string NetWealthDisplay => $"{NetWealth:N2}";
    public bool   IsOverlayVisible => ActiveOverlay is not null;

    [ObservableProperty]
    public partial string? Error { get; set; }

    public ObservableCollection<AccountGroupViewModel> Groups { get; } = [];

    [RelayCommand]
    private void OpenAddAccount()
    {
        ActiveOverlay = new AddEditAccountViewModel(
            _accountAgent,
            _groupAgent,
            OnOverlayClosed,
            _availableGroups,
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
            _groupAgent,
            OnOverlayClosed,
            _availableGroups,
            _availableCurrencies,
            result.Value);
    }

    [RelayCommand]
    private void StartAddGroup()
    {
        NewGroupName = string.Empty;
        IsAddingGroup = true;
    }

    [RelayCommand]
    private async Task ConfirmNewGroupAsync()
    {
        var name = NewGroupName.Trim();
        IsAddingGroup = false;
        NewGroupName = string.Empty;
        if (string.IsNullOrEmpty(name)) return;

        Error = null;
        var result = await _groupAgent.AddAsync(new AccountGroup { Id = Guid.NewGuid(), Name = name });
        if (result.IsSuccess)
            await LoadAsync();
        else
            Error = "Failed to create group. Please try again.";
    }

    [RelayCommand]
    private void CancelNewGroup()
    {
        IsAddingGroup = false;
        NewGroupName = string.Empty;
    }

    private void OnOverlayClosed()
    {
        ActiveOverlay = null;
        _ = LoadAsync();
    }

    public async Task LoadAsync()
    {
        var groupsResult     = await _groupAgent.FetchAllAsync();
        var accountsResult   = await _accountAgent.FetchAllAccountsAsync();
        var currenciesResult = await _currencyAgent.FetchAllCurrenciesAsync();

        if (currenciesResult.IsSuccess)
            _availableCurrencies = currenciesResult.Value!;

        if (!accountsResult.IsSuccess) return;

        var accounts = accountsResult.Value!;
        var dbGroups = groupsResult.IsSuccess ? groupsResult.Value! : [];
        _availableGroups = dbGroups;

        var accountsByGroup = accounts.ToLookup(a => a.Group?.Id);

        Groups.Clear();

        var ungrouped = new AccountGroupViewModel { Id = Guid.Empty, Name = "Ungrouped" };
        foreach (var account in accountsByGroup[null])
            ungrouped.Accounts.Add(ToRow(account));
        Groups.Add(ungrouped);

        foreach (var group in dbGroups.OrderBy(g => g.SortOrder).ThenBy(g => g.Name))
        {
            var vm = CreateGroupVm(group);
            foreach (var account in accountsByGroup[group.Id])
                vm.Accounts.Add(ToRow(account));
            Groups.Add(vm);
        }

        NetWealth = accounts.Sum(a => a.InitialBalance);
    }

    private AccountGroupViewModel CreateGroupVm(AccountGroup group)
    {
        var vm = new AccountGroupViewModel { Id = group.Id, Name = group.Name };
        vm.OnRenameConfirmed = (g, name) => _ = RenameGroupAsync(g, name);
        vm.OnDeleteRequested = g => _ = DeleteGroupAsync(g);
        return vm;
    }

    private async Task RenameGroupAsync(AccountGroupViewModel vm, string newName)
    {
        Error = null;
        var result = await _groupAgent.UpdateAsync(new AccountGroup { Id = vm.Id, Name = newName });
        if (result.IsSuccess)
            await LoadAsync();
        else
            Error = "Failed to rename group. Please try again.";
    }

    private async Task DeleteGroupAsync(AccountGroupViewModel vm)
    {
        Error = null;
        var result = await _groupAgent.DeleteAsync(new AccountGroup { Id = vm.Id, Name = vm.Name });
        if (result.IsSuccess)
            await LoadAsync();
        else
            Error = "Failed to delete group. Please try again.";
    }

    private AccountRowViewModel ToRow(Account account)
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
        row.EditCommand   = new RelayCommand(() => OpenEditAccountCommand.Execute(row));
        row.DeleteCommand = new RelayCommand(() => DeleteAccountCommand.Execute(row));
        return row;
    }
}
