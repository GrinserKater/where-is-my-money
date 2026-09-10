using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class AddEditAccountViewModel : ViewModelBase
{
    private readonly IAccountAgent _accountAgent;
    private readonly Action _onClose;
    private readonly Guid? _editId;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string CurrencyCode { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string InitialBalanceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial Guid? GroupId { get; set; }

    [ObservableProperty]
    public partial bool IsHidden { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmojiIconSelected))]
    public partial string? Icon { get; set; }

    [ObservableProperty]
    public partial bool IsEmojiInputVisible { get; set; }

    [ObservableProperty]
    public partial string EmojiInput { get; set; } = string.Empty;

    private static readonly HashSet<string> PredefinedIcons = ["card", "house", "person", "apps"];
    public bool IsEmojiIconSelected => Icon is not null && !PredefinedIcons.Contains(Icon);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoColorSelected))]
    public partial string? Color { get; set; }

    public bool IsNoColorSelected => Color is null;

    [ObservableProperty]
    public partial Currency? SelectedCurrency { get; set; }

    [ObservableProperty]
    public partial AccountGroupViewModel? SelectedGroup { get; set; }

    [ObservableProperty]
    public partial string? SaveError { get; set; }

    [ObservableProperty]
    public partial string? EmojiError { get; set; }

    public IReadOnlyList<Currency> AvailableCurrencies { get; }
    public IReadOnlyList<AccountGroupViewModel> AvailableGroups { get; }
    public bool IsEditMode => _editId.HasValue;
    public string Title => IsEditMode ? "Edit Account" : "New Account";

    public AddEditAccountViewModel(
        IAccountAgent accountAgent,
        Action onClose,
        IReadOnlyList<AccountGroupViewModel> availableGroups,
        IReadOnlyList<Currency> availableCurrencies,
        Account? editAccount = null)
    {
        _accountAgent = accountAgent;
        _onClose = onClose;
        AvailableGroups = availableGroups;
        AvailableCurrencies = availableCurrencies;
        _editId = editAccount?.Id;

        if (editAccount is not null)
        {
            Name = editAccount.Name;
            CurrencyCode = editAccount.Currency.Code;
            InitialBalanceText = editAccount.InitialBalance.ToString("F2", CultureInfo.InvariantCulture);
            GroupId = editAccount.Group?.Id;
            IsHidden = editAccount.IsHidden;
            Icon = editAccount.Icon;
            Color = editAccount.Color;
            SelectedCurrency = availableCurrencies.FirstOrDefault(c => c.Code == editAccount.Currency.Code);
            SelectedGroup = availableGroups.FirstOrDefault(g => g.Id == editAccount.Group?.Id);
        }
    }

    partial void OnSelectedCurrencyChanged(Currency? value)
        => CurrencyCode = value?.Code ?? string.Empty;

    partial void OnSelectedGroupChanged(AccountGroupViewModel? value)
        => GroupId = value?.Id;

    [RelayCommand]
    private void SelectIcon(string icon) => Icon = Icon == icon ? null : icon;

    [RelayCommand]
    private void OpenEmojiInput()
    {
        EmojiInput = IsEmojiIconSelected ? Icon! : string.Empty;
        IsEmojiInputVisible = true;
    }

    [RelayCommand]
    private void ConfirmEmoji()
    {
        EmojiError = null;
        var trimmed = EmojiInput.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            Icon = null;
            IsEmojiInputVisible = false;
            return;
        }

        var grapheme = System.Globalization.StringInfo.GetNextTextElement(trimmed);
        if (grapheme.All(c => c < 128))
        {
            EmojiError = "Please enter an emoji character.";
            return;
        }

        Icon = grapheme;
        IsEmojiInputVisible = false;
    }

    [RelayCommand]
    private void CancelEmojiInput() => IsEmojiInputVisible = false;

    [RelayCommand]
    private void SelectColor(string color) => Color = string.IsNullOrEmpty(color) ? null : color;

    private bool CanSave() => !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrEmpty(CurrencyCode);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        SaveError = null;
        decimal.TryParse(
            InitialBalanceText,
            NumberStyles.Any,
            CultureInfo.InvariantCulture,
            out var balance);

        var account = new Account
        {
            Id = _editId ?? Guid.NewGuid(),
            Name = Name,
            Currency = new Currency { Code = CurrencyCode },
            InitialBalance = balance,
            Group = GroupId.HasValue ? new AccountGroup { Id = GroupId.Value } : null,
            IsHidden = IsHidden,
            Icon = Icon,
            Color = Color,
        };

        var result = _editId.HasValue
            ? await _accountAgent.UpdateAccountAsync(account)
            : await _accountAgent.AddAccountAsync(account);

        if (result.IsSuccess)
            _onClose();
        else
            SaveError = "Failed to save account. Please try again.";
    }

    [RelayCommand]
    private void Cancel() => _onClose();
}
