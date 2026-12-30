using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The form of an account, to add one or to edit one, with the rules of the desktop app: the name and the currency are needed, a new
/// group is made when its name is typed, and a change of the balance of an edited account is saved as a balance adjustment. It reads what
/// it offers (the currencies, the groups, and the balance of an edited account) when <see cref="LoadCommand"/> runs.
/// </summary>
public partial class AccountEditorViewModel : ViewModelBase
{
    public static readonly IReadOnlyList<string> PredefinedIcons = ["card", "house", "person", "apps"];

    private readonly IAccountAgent      _accountAgent;
    private readonly IAccountGroupAgent _groupAgent;
    private readonly ICurrencyAgent     _currencyAgent;
    private readonly ITransactionAgent  _transactionAgent;
    private readonly Action             _onSaved;
    private readonly Action             _onCancel;
    private readonly Account?           _editAccount;

    private decimal _originalCurrentBalance;

    /// <param name="onSaved">Called when the account was saved; the form is closed then.</param>
    /// <param name="onCancel">Called when the form is cancelled.</param>
    /// <param name="editAccount">The account to edit; null to add a new one.</param>
    public AccountEditorViewModel(
        IAccountAgent accountAgent, IAccountGroupAgent groupAgent, ICurrencyAgent currencyAgent, ITransactionAgent transactionAgent,
        Action onSaved, Action onCancel, Account? editAccount = null)
    {
        _accountAgent     = accountAgent;
        _groupAgent       = groupAgent;
        _currencyAgent    = currencyAgent;
        _transactionAgent = transactionAgent;
        _onSaved          = onSaved;
        _onCancel         = onCancel;
        _editAccount      = editAccount;

        if (editAccount is not null)
        {
            Name           = editAccount.Name;
            IsHidden       = editAccount.IsHidden;
            Icon           = editAccount.Icon;
            Color          = editAccount.Color;
            GroupNameInput = editAccount.Group?.Name ?? string.Empty;
        }
    }

    public bool   IsEditMode => _editAccount is not null;
    public string Title      => IsEditMode ? "Edit Account" : "New Account";

    /// <summary>The currencies to choose from, in the order of the agent; empty until the form is loaded.</summary>
    public ObservableCollection<Currency> AvailableCurrencies { get; } = [];

    /// <summary>The groups that exist, to choose from; empty until the form is loaded.</summary>
    public ObservableCollection<AccountGroup> AvailableGroups { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(NameMessage))]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>What the field of the name says about its limit (null while the text is shorter).</summary>
    public string? NameMessage => FieldLimit.Message(Name.Length, Account.MaxNameLength);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial Currency? SelectedCurrency { get; set; }

    /// <summary>The balance as typed: the current balance of an edited account, the opening balance of a new one.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string BalanceText { get; set; } = string.Empty;

    /// <summary>What is wrong with the balance as typed; null when it is fine.</summary>
    public string? BalanceError => ReadBalance(out _);

    [ObservableProperty]
    public partial bool IsHidden { get; set; }

    /// <summary>The name of the group, as typed or chosen; a name that no group has makes a new group when the account is saved.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GroupMessage))]
    public partial string GroupNameInput { get; set; } = string.Empty;

    public string? GroupMessage => FieldLimit.Message(GroupNameInput.Trim().Length, AccountGroup.MaxNameLength);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmojiIconSelected))]
    public partial string? Icon { get; set; }

    public bool IsEmojiIconSelected => Icon is not null && !PredefinedIcons.Contains(Icon);

    [ObservableProperty]
    public partial string? Color { get; set; }

    [ObservableProperty]
    public partial bool IsEmojiInputVisible { get; set; }

    [ObservableProperty]
    public partial string EmojiInput { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? EmojiError { get; set; }

    /// <summary>The currencies, the groups and the balance are read, so the form can be filled in and saved.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsLoaded { get; private set; }

    /// <summary>What went wrong while the form was loaded (null when it was loaded).</summary>
    [ObservableProperty]
    public partial string? LoadError { get; private set; }

    [ObservableProperty]
    public partial string? SaveError { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; private set; }

    partial void OnBalanceTextChanged(string value) => OnPropertyChanged(nameof(BalanceError));

    /// <summary>Reads the currencies and the groups, and for an edited account its current balance.</summary>
    [RelayCommand]
    private async Task Load()
    {
        LoadError = null;
        IsLoaded  = false;

        var currencies = await _currencyAgent.FetchAllCurrenciesAsync();
        var groups     = await _groupAgent.FetchAllAsync();
        if (!currencies.IsSuccess || !groups.IsSuccess)
        {
            LoadError = "Failed to read the data. Please try again.";
            return;
        }

        decimal currentBalance = 0;
        if (_editAccount is not null)
        {
            var sums = await _transactionAgent.FetchTransactionSumsByAccountAsync();
            if (!sums.IsSuccess)
            {
                LoadError = "Failed to read the data. Please try again.";
                return;
            }
            currentBalance = _editAccount.InitialBalance + sums.Value!.GetValueOrDefault(_editAccount.Id);
        }

        AvailableCurrencies.Clear();
        foreach (var currency in currencies.Value!)
            AvailableCurrencies.Add(currency);
        AvailableGroups.Clear();
        foreach (var group in groups.Value!)
            AvailableGroups.Add(group);

        if (_editAccount is not null)
        {
            _originalCurrentBalance = currentBalance;
            BalanceText      = currentBalance.ToString("F2", CultureInfo.InvariantCulture);
            SelectedCurrency = AvailableCurrencies.FirstOrDefault(c => c.Code == _editAccount.Currency.Code);
        }

        IsLoaded = true;
    }

    [RelayCommand]
    private void SelectGroup(AccountGroup? group) => GroupNameInput = group?.Name ?? string.Empty;

    [RelayCommand]
    private void SelectIcon(string icon) => Icon = Icon == icon ? null : icon;

    [RelayCommand]
    private void OpenEmojiInput()
    {
        EmojiError          = null;
        EmojiInput          = IsEmojiIconSelected ? Icon! : string.Empty;
        IsEmojiInputVisible = true;
    }

    [RelayCommand]
    private void ConfirmEmoji()
    {
        EmojiError = null;
        var trimmed = EmojiInput.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            Icon                = null;
            IsEmojiInputVisible = false;
            return;
        }

        var grapheme = StringInfo.GetNextTextElement(trimmed);
        if (grapheme.All(c => c < 128))
        {
            EmojiError = "Please enter an emoji character.";
            return;
        }

        // To the user an emoji is one symbol, however many characters it is made of: the message says the symbol cannot be used, not
        // that it is long.
        if (grapheme.Length > Account.MaxIconLength)
        {
            EmojiError = "This symbol can't be used as an icon. Please pick a different emoji.";
            return;
        }

        Icon                = grapheme;
        IsEmojiInputVisible = false;
    }

    [RelayCommand]
    private void CancelEmojiInput()
    {
        EmojiError          = null;
        IsEmojiInputVisible = false;
    }

    private bool CanSave() =>
        IsLoaded && !IsSaving && !string.IsNullOrWhiteSpace(Name) && SelectedCurrency is not null && BalanceError is null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        SaveError = null;
        ReadBalance(out var balance);

        IsSaving = true;
        try
        {
            var group = await ResolveGroupAsync();
            if (group.Failed)
            {
                SaveError = "Failed to create group. Please try again.";
                return;
            }

            // An edited account keeps what the form does not show (the position in the list, whether it is archived, the external id).
            var account = (_editAccount ?? new Account()) with
            {
                Id             = _editAccount?.Id ?? Guid.NewGuid(),
                Name           = FieldLimit.Cut(Name.Trim(), Account.MaxNameLength),
                Currency       = new Currency { Code = SelectedCurrency!.Code },
                InitialBalance = IsEditMode ? _editAccount!.InitialBalance : balance,
                Group          = group.Group,
                IsHidden       = IsHidden,
                Icon           = Icon,
                Color          = Color,
            };

            var result = IsEditMode
                ? await _accountAgent.UpdateAccountAsync(account)
                : await _accountAgent.AddAccountAsync(account);
            if (!result.IsSuccess)
            {
                SaveError = "Failed to save account. Please try again.";
                return;
            }

            var delta = IsEditMode ? balance - _originalCurrentBalance : 0m;
            if (delta != 0)
            {
                var adjusted = await _transactionAgent.AddAsync(BalanceAdjustment(account.Id, delta));
                if (!adjusted.IsSuccess)
                {
                    SaveError = "Failed to adjust the balance. Please try again.";
                    return;
                }
            }
        }
        finally
        {
            IsSaving = false;
        }

        _onSaved();
    }

    [RelayCommand]
    private void Cancel() => _onCancel();

    /// <summary>The group of the account: none, one that exists (by its name), or a new one that is made now.</summary>
    private async Task<(bool Failed, AccountGroup? Group)> ResolveGroupAsync()
    {
        var typed = FieldLimit.Cut(GroupNameInput.Trim(), AccountGroup.MaxNameLength);
        if (typed.Length == 0)
            return (false, null);

        var existing = AvailableGroups.FirstOrDefault(g => string.Equals(g.Name, typed, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
            return (false, existing);

        var created = new AccountGroup { Id = Guid.NewGuid(), Name = typed };
        var result  = await _groupAgent.AddAsync(created);
        if (!result.IsSuccess)
            return (true, null);

        AvailableGroups.Add(created);
        return (false, created);
    }

    private Transaction BalanceAdjustment(Guid accountId, decimal delta)
    {
        var now      = DateTimeOffset.UtcNow;
        var currency = SelectedCurrency!.Code;
        return new Transaction
        {
            Id                  = Guid.CreateVersion7(),
            AccountId           = accountId,
            Type                = TransactionType.BalanceAdjustment,
            Amount              = Math.Abs(delta),
            ConvertedAmount     = Math.Abs(delta),
            Currency            = new Currency { Code = currency, Name = currency },
            AccountCurrencyCode = currency,
            ExchangeRate        = 1m,
            IsDebit             = delta < 0,
            TransactionDate     = now,
            CreatedAt           = now,
            UpdatedAt           = now,
        };
    }

    /// <summary>
    /// Reads <see cref="BalanceText"/>: a comma or a dot is the decimal separator, spaces are ignored. An empty text is 0, as on the desktop:
    /// a new account does not need an opening balance, and an edited account whose field is emptied gets a balance of 0.
    /// </summary>
    /// <returns>What is wrong with the text; null when it is fine.</returns>
    private string? ReadBalance(out decimal value)
    {
        value = 0;
        var text = new string(BalanceText.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (text.Length == 0)
            return null;

        var lastComma = text.LastIndexOf(',');
        var lastDot   = text.LastIndexOf('.');
        var separator = lastComma > lastDot ? ',' : '.';
        var other     = separator == ',' ? '.' : ',';

        // the separator that comes last is the decimal one; the other kind, if there is any, only groups the digits
        text = text.Replace(other.ToString(), string.Empty);
        if (text.Count(c => c == separator) > 1)
            return "Enter a valid amount.";

        text = text.Replace(separator, '.');
        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
            ? null
            : "Enter a valid amount.";
    }
}
