using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class AddEditAccountViewModel : ViewModelBase
{
    private readonly IAccountAgent       _accountAgent;
    private readonly IAccountGroupAgent  _groupAgent;
    private readonly ITransactionAgent?  _transactionAgent;
    private readonly Action              _onClose;
    private readonly Guid?               _editId;
    private readonly Account?            _editAccount;

    private decimal       _originalInitialBalance;
    private decimal       _originalCurrentBalance;
    private AccountGroup? _originalGroup;
    private string        _originalGroupNameInput = string.Empty;

    public Action<string>? OnGroupTextResetRequested { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string CurrencyCode { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string InitialBalanceText { get; set; } = string.Empty;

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
    public partial string? Color { get; set; }

    [ObservableProperty]
    public partial Currency? SelectedCurrency { get; set; }

    [ObservableProperty]
    public partial AccountGroup? SelectedGroup { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGroupChanged))]
    public partial string GroupNameInput { get; set; } = string.Empty;

    public bool IsGroupChanged => GroupNameInput != _originalGroupNameInput;

    [ObservableProperty]
    public partial string? SaveError { get; set; }

    [ObservableProperty]
    public partial string? EmojiError { get; set; }

    public IReadOnlyList<Currency>     AvailableCurrencies { get; }
    public IReadOnlyList<AccountGroup> AvailableGroups     { get; }
    public bool IsEditMode => _editId.HasValue;
    public string Title    => IsEditMode ? "Edit Account" : "New Account";

    public AddEditAccountViewModel(
        IAccountAgent accountAgent,
        IAccountGroupAgent groupAgent,
        Action onClose,
        IReadOnlyList<AccountGroup> availableGroups,
        IReadOnlyList<Currency> availableCurrencies,
        Account? editAccount = null,
        ITransactionAgent? transactionAgent = null,
        decimal? currentBalance = null)
    {
        _accountAgent      = accountAgent;
        _groupAgent        = groupAgent;
        _transactionAgent  = transactionAgent;
        _onClose           = onClose;
        AvailableGroups     = availableGroups;
        AvailableCurrencies = availableCurrencies;
        _editAccount = editAccount;
        _editId = editAccount?.Id;

        if (editAccount is not null)
        {
            Name               = editAccount.Name;
            CurrencyCode       = editAccount.Currency.Code;
            _originalInitialBalance = editAccount.InitialBalance;
            _originalCurrentBalance = currentBalance ?? editAccount.InitialBalance;
            InitialBalanceText = _originalCurrentBalance.ToString("F2", CultureInfo.InvariantCulture);
            IsHidden           = editAccount.IsHidden;
            Icon               = editAccount.Icon;
            Color              = editAccount.Color;
            SelectedCurrency   = availableCurrencies.FirstOrDefault(c => c.Code == editAccount.Currency.Code);
            SelectedGroup      = availableGroups.FirstOrDefault(g => g.Id == editAccount.Group?.Id);
            if (SelectedGroup is not null)
                GroupNameInput = SelectedGroup.Name;
        }
        _originalGroup          = SelectedGroup;
        _originalGroupNameInput = GroupNameInput;
    }

    partial void OnSelectedCurrencyChanged(Currency? value)
        => CurrencyCode = value?.Code ?? string.Empty;

    partial void OnSelectedGroupChanged(AccountGroup? value)
    {
        if (value is not null)
            GroupNameInput = value.Name;
    }

    [RelayCommand]
    private void SelectIcon(string icon) => Icon = Icon == icon ? null : icon;

    [RelayCommand]
    private void OpenEmojiInput()
    {
        EmojiError = null;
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

        var grapheme = StringInfo.GetNextTextElement(trimmed);
        if (grapheme.All(c => c < 128))
        {
            EmojiError = "Please enter an emoji character.";
            return;
        }

        // To the user an emoji is one symbol, however many characters it is made of: the message says the symbol cannot be
        // used, not that it is long.
        if (grapheme.Length > Account.MaxIconLength)
        {
            EmojiError = "This symbol can't be used as an icon. Please pick a different emoji.";
            return;
        }

        Icon = grapheme;
        IsEmojiInputVisible = false;
    }

    [RelayCommand]
    private void CancelEmojiInput()
    {
        EmojiError = null;
        IsEmojiInputVisible = false;
    }

    [RelayCommand]
    private void ConfirmGroup()
    {
        _originalGroup          = SelectedGroup;
        _originalGroupNameInput = GroupNameInput;
        OnPropertyChanged(nameof(IsGroupChanged));
    }

    [RelayCommand]
    private void CancelGroup()
    {
        SelectedGroup  = _originalGroup;
        GroupNameInput = _originalGroupNameInput;
        OnGroupTextResetRequested?.Invoke(_originalGroup?.Name ?? _originalGroupNameInput);
    }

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

        var resolvedGroup = SelectedGroup;
        if (resolvedGroup is null && !string.IsNullOrWhiteSpace(GroupNameInput))
        {
            var newGroup = new AccountGroup { Id = Guid.NewGuid(), Name = FieldLimit.Cut(GroupNameInput.Trim(), AccountGroup.MaxNameLength) };
            var createResult = await _groupAgent.AddAsync(newGroup);
            if (!createResult.IsSuccess)
            {
                SaveError = "Failed to create group. Please try again.";
                return;
            }
            resolvedGroup = newGroup;
        }

        // An edited account keeps what the dialog does not show (the position in the list, whether it is archived, the external id).
        var account = (_editAccount ?? new Account()) with
        {
            Id             = _editId ?? Guid.NewGuid(),
            Name           = FieldLimit.Cut(Name.Trim(), Account.MaxNameLength),
            Currency       = new Currency { Code = CurrencyCode },
            InitialBalance = IsEditMode ? _originalInitialBalance : balance,
            Group          = resolvedGroup,
            IsHidden       = IsHidden,
            Icon           = Icon,
            Color          = Color,
        };

        var result = _editId.HasValue
            ? await _accountAgent.UpdateAccountAsync(account)
            : await _accountAgent.AddAccountAsync(account);

        if (!result.IsSuccess)
        {
            SaveError = "Failed to save account. Please try again.";
            return;
        }

        if (IsEditMode && _transactionAgent is not null)
        {
            var delta = balance - _originalCurrentBalance;
            if (delta != 0)
            {
                var tx = new Transaction
                {
                    Id                  = Guid.CreateVersion7(),
                    AccountId           = _editId!.Value,
                    Type                = TransactionType.BalanceAdjustment,
                    Amount              = Math.Abs(delta),
                    ConvertedAmount     = Math.Abs(delta),
                    Currency            = new Currency { Code = CurrencyCode, Name = CurrencyCode },
                    AccountCurrencyCode = CurrencyCode,
                    ExchangeRate        = 1m,
                    IsDebit             = delta < 0,
                    TransactionDate     = DateTimeOffset.UtcNow,
                    CreatedAt           = DateTimeOffset.UtcNow,
                    UpdatedAt           = DateTimeOffset.UtcNow,
                };
                await _transactionAgent.AddAsync(tx);
            }
        }

        _onClose();
    }

    [RelayCommand]
    private void Cancel() => _onClose();
}
