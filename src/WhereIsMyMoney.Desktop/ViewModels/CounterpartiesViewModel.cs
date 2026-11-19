using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>One window for both counterparty lists, with a Payees and a Payers tab.</summary>
public partial class CounterpartiesViewModel : ViewModelBase
{
    private const string ActiveBackground   = "#7C6AF7";
    private const string InactiveBackground = "#1C1C28";
    private const string ActiveText         = "#FFFFFF";
    private const string InactiveText       = "#7A7A90";

    private readonly Action _onClose;

    public CounterpartiesViewModel(ICounterpartyAgent counterpartyAgent, Action onClose)
    {
        _onClose = onClose;
        Payees   = new CounterpartyManagementViewModel(counterpartyAgent, CounterpartyKind.Payee, onClose);
        Payers   = new CounterpartyManagementViewModel(counterpartyAgent, CounterpartyKind.Payer, onClose);
    }

    public string Title => "Counterparties";

    public CounterpartyManagementViewModel Payees { get; }
    public CounterpartyManagementViewModel Payers { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedList))]
    [NotifyPropertyChangedFor(nameof(PayeesTabBackground))]
    [NotifyPropertyChangedFor(nameof(PayeesTabTextColor))]
    [NotifyPropertyChangedFor(nameof(PayersTabBackground))]
    [NotifyPropertyChangedFor(nameof(PayersTabTextColor))]
    public partial CounterpartyKind SelectedKind { get; private set; } = CounterpartyKind.Payee;

    public CounterpartyManagementViewModel SelectedList => SelectedKind == CounterpartyKind.Payee ? Payees : Payers;

    public string PayeesTabBackground => SelectedKind == CounterpartyKind.Payee ? ActiveBackground : InactiveBackground;
    public string PayeesTabTextColor  => SelectedKind == CounterpartyKind.Payee ? ActiveText : InactiveText;
    public string PayersTabBackground => SelectedKind == CounterpartyKind.Payer ? ActiveBackground : InactiveBackground;
    public string PayersTabTextColor  => SelectedKind == CounterpartyKind.Payer ? ActiveText : InactiveText;

    // Sequential on purpose: both lists share one DbContext, which does not allow concurrent queries.
    public async Task LoadAsync()
    {
        await Payees.LoadAsync();
        await Payers.LoadAsync();
    }

    [RelayCommand]
    private void ShowPayees() => Select(CounterpartyKind.Payee);

    [RelayCommand]
    private void ShowPayers() => Select(CounterpartyKind.Payer);

    [RelayCommand]
    private void Close() => _onClose();

    private void Select(CounterpartyKind kind)
    {
        if (kind == SelectedKind) return;

        SelectedList.DiscardUnsavedChanges();
        SelectedKind = kind;
    }
}
