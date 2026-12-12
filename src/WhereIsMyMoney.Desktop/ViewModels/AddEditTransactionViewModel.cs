using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class AddEditTransactionViewModel : ViewModelBase
{
    private readonly Guid              _accountId;
    private readonly string            _accountCurrencyCode;
    private readonly ITransactionAgent _transactionAgent;
    private readonly ICurrencyAgent    _currencyAgent;
    private readonly ICategoryAgent?   _categoryAgent;
    private readonly ICounterpartyAgent? _counterpartyAgent;
    private readonly ITagAgent?          _tagAgent;
    private readonly IReadOnlyList<Guid> _editTagIds;
    private          bool                _tagsLoaded;
    private readonly Action            _onClose;

    /// <summary>True once the transaction was saved (set just before the window is closed), so that whoever closes the window can tell a save from a cancel.</summary>
    public bool IsSaved { get; private set; }
    private readonly Guid?             _editId;
    private readonly string?           _editCurrencyCode;
    private readonly decimal?          _editExchangeRate;
    private readonly Guid?             _editCategoryId;
    private readonly Guid?             _editCounterpartyId;
    private readonly Func<IReadOnlyList<AccountPickerItem>>? _accountsProvider;
    private readonly Transaction?      _editDebit;
    private readonly Transaction?      _editCredit;
    private readonly bool              _isEditingTransfer;
    private readonly decimal           _editSourceAmount;
    private readonly decimal           _editTargetAmount;
    private readonly decimal           _editRate = 1m;
    private          TransactionType   _typeBeforeTransfer = TransactionType.Expense;
    private readonly TransactionType   _editType;
    private readonly DateTimeOffset    _originalCreatedAt;
    private readonly bool              _editIsImported;
    private readonly DateTimeOffset?   _editImportedAt;
    private readonly DateTime          _defaultDate;
    private          int               _originalHash;
    private          IReadOnlyList<CounterpartyPickerItem> _payeeItems = [];
    private          IReadOnlyList<CounterpartyPickerItem> _payerItems = [];
    private          IReadOnlyList<string>                 _payeeArchivedNames = [];
    private          IReadOnlyList<string>                 _payerArchivedNames = [];
    private          bool                                  _counterpartiesLoaded;

    /// <summary>Category field: suggestions from the category list; a new name creates a category on save.</summary>
    public SuggestionFieldViewModel<CategoryPickerItem> CategoryField { get; } = new();

    /// <summary>Payee (expense) or payer (income) field; the list changes with the transaction type.</summary>
    public SuggestionFieldViewModel<CounterpartyPickerItem> CounterpartyField { get; } = new();

    /// <summary>Tags of the transaction: chips plus a field for adding more.</summary>
    public TagsFieldViewModel TagsField { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(IsIncome))]
    [NotifyPropertyChangedFor(nameof(IsExpense))]
    [NotifyPropertyChangedFor(nameof(IncomeBackground))]
    [NotifyPropertyChangedFor(nameof(IncomeBorder))]
    [NotifyPropertyChangedFor(nameof(IncomeTextColor))]
    [NotifyPropertyChangedFor(nameof(ExpenseBackground))]
    [NotifyPropertyChangedFor(nameof(ExpenseBorder))]
    [NotifyPropertyChangedFor(nameof(ExpenseTextColor))]
    [NotifyPropertyChangedFor(nameof(CounterpartyLabel))]
    [NotifyPropertyChangedFor(nameof(CounterpartyArchivedHint))]
    [NotifyPropertyChangedFor(nameof(IsTransfer))]
    [NotifyPropertyChangedFor(nameof(TransferBackground))]
    [NotifyPropertyChangedFor(nameof(TransferBorder))]
    [NotifyPropertyChangedFor(nameof(TransferTextColor))]
    [NotifyPropertyChangedFor(nameof(IsExchangeRateEnabled))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateOpacity))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    [NotifyPropertyChangedFor(nameof(HasTwoAmounts))]
    [NotifyPropertyChangedFor(nameof(AmountLabel))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    public partial TransactionType SelectedType { get; set; } = TransactionType.Expense;

    public string CounterpartyLabel        => IsIncome ? "PAYER" : "PAYEE";
    public string CounterpartyArchivedHint => IsIncome ? "Archived payer" : "Archived payee";

    public bool   IsIncome  => SelectedType == TransactionType.Income;
    public bool   IsExpense => SelectedType == TransactionType.Expense;

    public string IncomeBackground  => IsIncome  ? "#1B2E1B" : "#1C1C28";
    public string IncomeBorder      => IsIncome  ? "#4CAF50" : "#30303E";
    public string IncomeTextColor   => IsIncome  ? "#4CAF50" : "#7A7A90";
    public string ExpenseBackground => IsExpense ? "#2E1B1B" : "#1C1C28";
    public string ExpenseBorder     => IsExpense ? "#EF5350" : "#30303E";
    public string ExpenseTextColor  => IsExpense ? "#EF5350" : "#7A7A90";

    public bool   IsTransfer         => SelectedType == TransactionType.Transfer;
    public string TransferBackground => IsTransfer ? "#25203F" : "#1C1C28";
    public string TransferBorder     => IsTransfer ? "#7C6AF7" : "#30303E";
    public string TransferTextColor  => IsTransfer ? "#7C6AF7" : "#7A7A90";

    /// <summary>The accounts a transfer can start from or end on.</summary>
    public ObservableCollection<AccountPickerItem> AvailableAccounts { get; } = [];

    /// <summary>The accounts a transfer can end on: the available accounts without the source account.</summary>
    public ObservableCollection<AccountPickerItem> TargetAccounts { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(IsExchangeRateEnabled))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateOpacity))]
    [NotifyPropertyChangedFor(nameof(HasTwoAmounts))]
    [NotifyPropertyChangedFor(nameof(AmountLabel))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    public partial AccountPickerItem? SourceAccount { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(IsExchangeRateEnabled))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateOpacity))]
    [NotifyPropertyChangedFor(nameof(HasTwoAmounts))]
    [NotifyPropertyChangedFor(nameof(TargetAmountLabel))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    public partial AccountPickerItem? TargetAccount { get; set; }

    /// <summary>The amount that arrives on the target account (shown when its currency differs from the source's).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string TargetAmountText { get; set; } = string.Empty;

    /// <summary>A transfer between accounts in different currencies has a source and a target amount.</summary>
    public bool HasTwoAmounts =>
        IsTransfer && SourceAccount is not null && TargetAccount is not null
        && SourceAccount.CurrencyCode != TargetAccount.CurrencyCode;

    public string AmountLabel       => IsTransfer && SourceAccount is not null ? $"AMOUNT ({SourceAccount.CurrencyCode})" : "AMOUNT";
    public string TargetAmountLabel => TargetAccount is not null ? $"AMOUNT ({TargetAccount.CurrencyCode})" : "AMOUNT";

    /// <summary>The rate as "1 SOURCE = rate TARGET" (target currency per one unit of the source currency).</summary>
    public string? ExchangeRateHint =>
        HasTwoAmounts && ExchangeRate > 0
            ? $"1 {SourceAccount!.CurrencyCode} = {ExchangeRate.ToString("0.####", CultureInfo.InvariantCulture)} {TargetAccount!.CurrencyCode}"
            : null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial string AmountText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial DateTime? SelectedDate { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int TimeHour { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial int TimeMinute { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? Description { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? Note { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? Color { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(IsExchangeRateEnabled))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateOpacity))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial Currency? SelectedCurrency { get; set; }

    /// <summary>The currency that was chosen last: while the user types in the currency box there is none (a text is no currency yet), and Escape puts this one back.</summary>
    private Currency? _lastCurrency;

    /// <summary>Whether the list of the currency box is open (two-way with the box), so that Escape closes it before it closes the dialog.</summary>
    [ObservableProperty]
    public partial bool IsCurrencyListOpen { get; set; }

    public double ExchangeRateOpacity => IsExchangeRateEnabled ? 1.0 : 0.4;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    public partial decimal ExchangeRate { get; set; } = 1m;

    /// <summary>
    /// What the rate boxes hold. An empty text is a normal state while someone types, so the boxes are not bound to the number itself
    /// (an empty text cannot be converted to one, and the box showed the exception, #79): a text that is a rate (a number greater than 0)
    /// sets <see cref="ExchangeRate"/>, any other text sets it to 0, which nothing treats as a rate.
    /// </summary>
    [ObservableProperty]
    public partial string ExchangeRateText { get; set; } = FormatRate(1m);

    /// <summary>The last rate that was valid: the rate boxes bring it back when they are left with a text that is no rate.</summary>
    private decimal _lastValidRate = 1m;

    /// <summary>Set while one of <see cref="ExchangeRate"/> and <see cref="ExchangeRateText"/> follows the other, so that they do not go in circles.</summary>
    private bool _followingRate;

    private const string RateFormat = "0.0000########################";

    private static string FormatRate(decimal rate) => rate.ToString(RateFormat, CultureInfo.CurrentCulture);

    /// <summary>The rate boxes read numbers the way they always did: by the culture of the system.</summary>
    private static bool TryParseRate(string? text, out decimal rate) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out rate) && rate > 0;

    /// <summary>
    /// A rate box that is left with a text that is no rate shows the last valid rate again, so that the dialog is never left with a rate
    /// that cannot be saved. A text that is a rate stays as it was typed.
    /// </summary>
    public void CommitExchangeRateText()
    {
        if (ExchangeRate <= 0)
            ExchangeRate = _lastValidRate;
    }

    [ObservableProperty]
    public partial string? SaveError { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Currency> AvailableCurrencies { get; set; } = [];

    [ObservableProperty]
    public partial bool IsDetailsExpanded { get; set; }

    public bool IsExchangeRateEnabled =>
        IsTransfer
            ? HasTwoAmounts
            : SelectedCurrency is not null && SelectedCurrency.Code != _accountCurrencyCode;

    public string AccountAmountDisplay
    {
        get
        {
            if (!decimal.TryParse(AmountText, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                return $"0.00 {_accountCurrencyCode}";
            return $"{amount * ExchangeRate:N2} {_accountCurrencyCode}";
        }
    }

    public bool   IsEditMode => _editId.HasValue;
    public string Title      => !IsEditMode ? "New Transaction" : _isEditingTransfer ? "Edit Transfer" : "Edit Transaction";

    public AddEditTransactionViewModel(
        Guid accountId,
        string accountCurrencyCode,
        Action onClose,
        ITransactionAgent transactionAgent,
        ICurrencyAgent currencyAgent,
        ICategoryAgent? categoryAgent = null,
        Transaction? editTransaction = null,
        ICounterpartyAgent? counterpartyAgent = null,
        ITagAgent? tagAgent = null,
        Func<IReadOnlyList<AccountPickerItem>>? accountsProvider = null,
        Transaction? editOtherLeg = null)
    {
        _accountId           = accountId;
        _accountCurrencyCode = accountCurrencyCode;
        _transactionAgent    = transactionAgent;
        _currencyAgent       = currencyAgent;
        _categoryAgent       = categoryAgent;
        _counterpartyAgent   = counterpartyAgent;
        _tagAgent            = tagAgent;
        _editTagIds          = editTransaction?.TagIds ?? [];
        _onClose             = onClose;
        _editId              = editTransaction?.Id;
        _accountsProvider    = accountsProvider;
        _isEditingTransfer   = editTransaction?.Type == TransactionType.Transfer;
        if (_isEditingTransfer)
        {
            // The form shows the transfer as a whole, whichever of its two legs was opened.
            (_editDebit, _editCredit) = editTransaction!.IsDebit
                ? (editTransaction, editOtherLeg)
                : (editOtherLeg, editTransaction);

            // Each leg holds its amount in its own account's currency (ConvertedAmount in both formats).
            _editSourceAmount = _editDebit?.ConvertedAmount ?? 0m;
            _editTargetAmount = _editCredit?.ConvertedAmount ?? 0m;
            // A leg in the account's own currency stores the rate; an older transfer (money in the target
            // currency on the source leg) did not, so its rate is worked out from the two amounts.
            var storesRate = _editDebit is not null && _editDebit.Currency.Code == _editDebit.AccountCurrencyCode;
            _editRate = storesRate
                ? _editDebit!.ExchangeRate
                : _editSourceAmount > 0 ? Math.Round(_editTargetAmount / _editSourceAmount, 4) : 1m;
        }
        _editCurrencyCode    = editTransaction?.Currency.Code;
        _editExchangeRate    = _isEditingTransfer ? _editRate : editTransaction?.ExchangeRate;
        _editCategoryId      = editTransaction?.CategoryId;
        _editCounterpartyId  = editTransaction?.CounterpartyId;
        _editType            = editTransaction?.Type ?? TransactionType.Expense;
        _originalCreatedAt   = editTransaction?.CreatedAt ?? DateTimeOffset.UtcNow;
        _editIsImported      = editTransaction?.IsImported ?? false;
        _editImportedAt      = editTransaction?.ImportedAt;

        var now = DateTimeOffset.Now;

        if (editTransaction is not null)
        {
            SelectedType = editTransaction.Type;
            AmountText   = _isEditingTransfer
                ? FormatAmount(_editSourceAmount)
                : editTransaction.Amount.ToString("F2", CultureInfo.InvariantCulture);
            Description  = editTransaction.Description;
            Note         = editTransaction.Note;
            Color        = editTransaction.Color;
            IsDetailsExpanded = Description is not null || Note is not null || Color is not null || _editCategoryId.HasValue || _editCounterpartyId.HasValue || _editTagIds.Count > 0;

            var local  = editTransaction.TransactionDate.ToLocalTime().DateTime;
            _defaultDate = local;
            TimeHour     = local.Hour;
            TimeMinute   = local.Minute;
        }
        else
        {
            _defaultDate = now.DateTime;
            TimeHour     = now.Hour;
            TimeMinute   = now.Minute;
        }

        CategoryField.PropertyChanged     += OnFieldChanged;
        CounterpartyField.PropertyChanged += OnFieldChanged;
        TagsField.Changed                 += (_, _) => SaveCommand.NotifyCanExecuteChanged();
    }

    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ISuggestionFieldViewModel.Text) or nameof(ISuggestionFieldViewModel.SelectedItem))
            SaveCommand.NotifyCanExecuteChanged();
    }

    public async Task LoadAsync()
    {
        var currencyResult = await _currencyAgent.FetchAllCurrenciesAsync();
        if (!currencyResult.IsSuccess) return;

        AvailableCurrencies = currencyResult.Value!;

        var targetCode   = _editCurrencyCode ?? _accountCurrencyCode;
        SelectedCurrency = AvailableCurrencies.FirstOrDefault(c => c.Code == targetCode)
                           ?? AvailableCurrencies.FirstOrDefault(c => c.Code == _accountCurrencyCode);

        if (_editId.HasValue && _editExchangeRate is { } rate)
            ExchangeRate = rate;

        LoadAccounts();

        if (_categoryAgent is not null)
        {
            var categoryResult = await _categoryAgent.FetchAllAsync();
            if (categoryResult.IsSuccess)
            {
                var all        = categoryResult.Value!;
                var parentDict = all.ToDictionary(c => c.Id, c => c.Name);
                var archivedRootNames = all
                    .Where(c => c.IsArchived && c.ParentId is null)
                    .Select(c => c.Name)
                    .ToList();
                var items = all
                    .Where(c => !c.IsArchived || c.Id == _editCategoryId)
                    .Select(c => new CategoryPickerItem(
                        c.Id,
                        c.Name,
                        c.ParentId.HasValue && parentDict.TryGetValue(c.ParentId.Value, out var pn) ? pn : null,
                        c.IsArchived))
                    .OrderBy(c => c.ParentName ?? c.Name)
                    .ThenBy(c => c.Name)
                    .ToList();
                CategoryField.SetItems(items, archivedRootNames);
                if (_editCategoryId.HasValue)
                    CategoryField.Select(items.FirstOrDefault(c => c.Id == _editCategoryId.Value));
            }
        }

        if (_counterpartyAgent is not null)
        {
            var counterpartyResult = await _counterpartyAgent.FetchAllAsync();
            if (counterpartyResult.IsSuccess)
            {
                var all = counterpartyResult.Value!;
                (_payeeItems, _payeeArchivedNames) = BuildCounterpartyItems(all, CounterpartyKind.Payee);
                (_payerItems, _payerArchivedNames) = BuildCounterpartyItems(all, CounterpartyKind.Payer);
                _counterpartiesLoaded = true;
                ApplyCounterpartyKind();
            }
        }

        if (_tagAgent is not null)
        {
            var tagResult = await _tagAgent.FetchAllAsync();
            if (tagResult.IsSuccess)
            {
                TagsField.Load(tagResult.Value!, _editTagIds);
                _tagsLoaded = true;
            }
        }

        SelectedDate = _defaultDate;

        if (IsEditMode)
        {
            _originalHash = ComputeHash();
            SaveCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnSelectedCurrencyChanged(Currency? value)
    {
        if (value is not null)
            _lastCurrency = value;
        if (!IsExchangeRateEnabled)
            ExchangeRate = 1m;
    }

    partial void OnSourceAccountChanged(AccountPickerItem? oldValue, AccountPickerItem? newValue)
    {
        UpdateTargetAccounts(oldValue, newValue);
        SyncTransferCurrency();
        ResetTransferRateWhenNotConverting();
        RecalculateTargetAmount();
    }

    partial void OnTargetAccountChanged(AccountPickerItem? value)
    {
        ResetTransferRateWhenNotConverting();
        RecalculateTargetAmount();
    }

    /// <summary>
    /// A transfer between accounts of the same currency has no rate. The accounts say nothing about the rate of a plain
    /// transaction (it follows the chosen currency), so opening one for editing must not reset the rate it was saved with.
    /// </summary>
    private void ResetTransferRateWhenNotConverting()
    {
        if (IsTransfer && !HasTwoAmounts)
            ExchangeRate = 1m;
    }

    // ── Amounts of a transfer between currencies ────────────────────────────────
    // Editing the source amount or the rate recalculates the target amount; editing the target amount
    // recalculates the source amount (the rate stays). All amounts are rounded to two decimals.

    private bool _syncingAmounts;

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static bool TryAmount(string? text, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out value);

    private static decimal AmountOrZero(string? text) => TryAmount(text, out var value) ? value : 0m;

    private static string FormatAmount(decimal value) => value.ToString("F2", CultureInfo.InvariantCulture);

    partial void OnAmountTextChanged(string value) => RecalculateTargetAmount();

    partial void OnTargetAmountTextChanged(string value) => RecalculateSourceAmount();

    partial void OnExchangeRateChanged(decimal value)
    {
        if (value > 0)
            _lastValidRate = value;
        if (!_followingRate)
            FollowRate(() => ExchangeRateText = FormatRate(value));   // a rate set by the program shows in the boxes, one typed there is not rewritten
        RecalculateTargetAmount();
    }

    partial void OnExchangeRateTextChanged(string value)
    {
        if (!_followingRate)
            FollowRate(() => ExchangeRate = TryParseRate(value, out var rate) ? rate : 0m);
    }

    private void FollowRate(Action follow)
    {
        _followingRate = true;
        try { follow(); }
        finally { _followingRate = false; }
    }

    private void RecalculateTargetAmount()
    {
        if (_syncingAmounts || !IsTransfer) return;
        _syncingAmounts = true;
        try
        {
            if (!HasTwoAmounts)
                TargetAmountText = AmountText;
            else if (TryAmount(AmountText, out var source) && source > 0 && ExchangeRate > 0)
                TargetAmountText = FormatAmount(Round2(source * ExchangeRate));
            else
                TargetAmountText = string.Empty;
        }
        finally
        {
            _syncingAmounts = false;
        }
    }

    private void RecalculateSourceAmount()
    {
        if (_syncingAmounts || !IsTransfer || !HasTwoAmounts) return;
        _syncingAmounts = true;
        try
        {
            AmountText = TryAmount(TargetAmountText, out var target) && target > 0 && ExchangeRate > 0
                ? FormatAmount(Round2(target / ExchangeRate))
                : string.Empty;
        }
        finally
        {
            _syncingAmounts = false;
        }
    }

    /// <summary>The target list offers every account except the source; choosing the current target as the source clears the target.</summary>
    private void UpdateTargetAccounts(AccountPickerItem? oldSource, AccountPickerItem? newSource)
    {
        if (newSource is not null && TargetAccount?.Id == newSource.Id)
            TargetAccount = null;

        if (oldSource is not null
            && AvailableAccounts.Any(a => a.Id == oldSource.Id)
            && !TargetAccounts.Any(a => a.Id == oldSource.Id))
        {
            var index = TargetAccounts
                .TakeWhile(a => string.Compare(a.Name, oldSource.Name, StringComparison.OrdinalIgnoreCase) < 0)
                .Count();
            TargetAccounts.Insert(index, oldSource);
        }

        if (newSource is not null && TargetAccounts.FirstOrDefault(a => a.Id == newSource.Id) is { } sourceInTargets)
            TargetAccounts.Remove(sourceInTargets);
    }

    partial void OnSelectedTypeChanged(TransactionType oldValue, TransactionType newValue)
    {
        // Income and expense have separate payee and payer lists, so changing between them clears the field.
        // A transfer only hides the field: going back to the type it came from keeps what was typed.
        if (newValue == TransactionType.Transfer)
            _typeBeforeTransfer = oldValue;

        var visitingTransfer = newValue == TransactionType.Transfer
                               || (oldValue == TransactionType.Transfer && newValue == _typeBeforeTransfer);
        if (_counterpartiesLoaded && !visitingTransfer)
            ApplyCounterpartyKind();

        if (newValue == TransactionType.Transfer)
        {
            SyncTransferCurrency();
            RecalculateTargetAmount();
        }
        else if (oldValue == TransactionType.Transfer && !IsEditMode)
        {
            // Back to a plain transaction: the currency is the account's again.
            SelectedCurrency = AvailableCurrencies.FirstOrDefault(c => c.Code == _accountCurrencyCode) ?? SelectedCurrency;
            ExchangeRate     = 1m;
        }
    }

    /// <summary>The currency of a transfer's main amount is the currency of the source account.</summary>
    private void SyncTransferCurrency()
    {
        if (!IsTransfer || SourceAccount is null) return;
        SelectedCurrency = AvailableCurrencies.FirstOrDefault(c => c.Code == SourceAccount.CurrencyCode) ?? SelectedCurrency;
    }

    /// <summary>Fills the account lists (active accounts, plus the ones of the edited transfer) and picks the defaults.</summary>
    private void LoadAccounts()
    {
        if (_accountsProvider is null) return;

        var keep = new HashSet<Guid>();
        if (_editDebit is not null)  keep.Add(_editDebit.AccountId);
        if (_editCredit is not null) keep.Add(_editCredit.AccountId);

        AvailableAccounts.Clear();
        foreach (var account in _accountsProvider()
                     .Where(a => !a.IsArchived || keep.Contains(a.Id))
                     .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
            AvailableAccounts.Add(account);

        TargetAccounts.Clear();
        foreach (var account in AvailableAccounts)
            TargetAccounts.Add(account);

        if (_isEditingTransfer)
        {
            SourceAccount = AvailableAccounts.FirstOrDefault(a => a.Id == _editDebit?.AccountId);
            TargetAccount = AvailableAccounts.FirstOrDefault(a => a.Id == _editCredit?.AccountId);
        }
        else
        {
            SourceAccount = AvailableAccounts.FirstOrDefault(a => a.Id == _accountId);
        }

        SyncTransferCurrency();

        if (_isEditingTransfer)
        {
            // Setting the accounts recalculated the amounts: put back exactly what the transfer was saved with.
            _syncingAmounts = true;
            try
            {
                AmountText       = FormatAmount(_editSourceAmount);
                TargetAmountText = FormatAmount(_editTargetAmount);
                ExchangeRate     = HasTwoAmounts ? _editRate : 1m;
            }
            finally
            {
                _syncingAmounts = false;
            }
        }
    }

    private (IReadOnlyList<CounterpartyPickerItem> Items, IReadOnlyList<string> ArchivedNames) BuildCounterpartyItems(
        IReadOnlyList<Counterparty> all, CounterpartyKind kind)
    {
        var ofKind = all.Where(c => c.Kind == kind).ToList();
        var items = ofKind
            .Where(c => !c.IsArchived || c.Id == _editCounterpartyId)
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(c => new CounterpartyPickerItem(c.Id, c.Name, c.IsArchived))
            .ToList();
        var archivedNames = ofKind.Where(c => c.IsArchived).Select(c => c.Name).ToList();
        return (items, archivedNames);
    }

    /// <summary>Offers the list that matches the type and empties the field; editing back to the original type restores the original value.</summary>
    private void ApplyCounterpartyKind()
    {
        var items = IsIncome ? _payerItems : _payeeItems;
        CounterpartyField.SetItems(items, IsIncome ? _payerArchivedNames : _payeeArchivedNames);
        CounterpartyField.Clear();

        if (IsEditMode && SelectedType == _editType && _editCounterpartyId is { } originalId)
            CounterpartyField.Select(items.FirstOrDefault(i => i.Id == originalId));
    }

    /// <summary>Closes an open suggestion list; returns whether one was open.</summary>
    public bool CloseOpenSuggestions()
    {
        var wasOpen = CategoryField.IsDropDownOpen || CounterpartyField.IsDropDownOpen || TagsField.Input.IsDropDownOpen || IsCurrencyListOpen;
        TagsField.CloseSuggestions();
        CategoryField.IsDropDownOpen     = false;
        CounterpartyField.IsDropDownOpen = false;
        if (IsCurrencyListOpen)
        {
            IsCurrencyListOpen = false;
            SelectedCurrency ??= _lastCurrency;   // a text typed in the box was no currency: Escape leaves the currency as it was
        }
        return wasOpen;
    }

    // The type of an existing transaction cannot change between plain and transfer: a transfer's direction
    // follows from its accounts, and a plain transaction has only one account.
    private bool CanChooseIncomeOrExpense() => !_isEditingTransfer;
    private bool CanChooseTransfer()        => !IsEditMode;

    [RelayCommand(CanExecute = nameof(CanChooseIncomeOrExpense))] private void SelectIncome()  => SelectedType = TransactionType.Income;
    [RelayCommand(CanExecute = nameof(CanChooseIncomeOrExpense))] private void SelectExpense() => SelectedType = TransactionType.Expense;
    [RelayCommand(CanExecute = nameof(CanChooseTransfer))]        private void SelectTransfer() => SelectedType = TransactionType.Transfer;

    [RelayCommand]
    private void ToggleDetails() => IsDetailsExpanded = !IsDetailsExpanded;

    private bool IsDirty() => !IsEditMode || ComputeHash() != _originalHash;

    private int ComputeHash()
    {
        decimal.TryParse(AmountText, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount);
        var hc = new HashCode();
        hc.Add(SelectedType);
        hc.Add(amount);
        hc.Add(SelectedDate?.Date);
        hc.Add(TimeHour);
        hc.Add(TimeMinute);
        hc.Add(string.IsNullOrWhiteSpace(Description) ? null : Description.Trim());
        hc.Add(string.IsNullOrWhiteSpace(Note) ? null : Note.Trim());
        hc.Add(Color);
        hc.Add(SelectedCurrency?.Code);
        hc.Add(ExchangeRate);
        hc.Add(CategoryField.Key);
        hc.Add(CounterpartyField.Key);
        hc.Add(TagsField.Key);
        hc.Add(IsTransfer ? SourceAccount?.Id : null);
        hc.Add(IsTransfer ? TargetAccount?.Id : null);
        hc.Add(IsTransfer && HasTwoAmounts ? AmountOrZero(TargetAmountText) : (decimal?)null);
        return hc.ToHashCode();
    }

    private bool CanSave()
    {
        if (!decimal.TryParse(AmountText, NumberStyles.Any, CultureInfo.InvariantCulture, out var a) || a <= 0)
            return false;
        if (SelectedCurrency is null)
            return false;
        if (IsExchangeRateEnabled && ExchangeRate <= 0)
            return false;
        if (IsTransfer && !IsTransferComplete())
            return false;
        if (!SelectedDate.HasValue)
            return false;
        if (TimeHour < 0 || TimeHour > 23 || TimeMinute < 0 || TimeMinute > 59)
            return false;
        return IsDirty();
    }

    private bool IsTransferComplete() =>
        SourceAccount is not null && TargetAccount is not null
        && SourceAccount.Id != TargetAccount.Id
        && (!HasTwoAmounts || (ExchangeRate > 0 && AmountOrZero(TargetAmountText) > 0));

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        SaveError = null;

        decimal.TryParse(AmountText, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount);

        DateTimeOffset transactionDate;
        try
        {
            transactionDate = TransactionTime.Compose(SelectedDate!.Value, TimeHour, TimeMinute, TimeZoneInfo.Local);
        }
        catch
        {
            SaveError = "Invalid date or time.";
            return;
        }

        // A transfer has no category, payee or payer, or tags: whatever was typed there is never stored.
        if (IsTransfer)
        {
            await SaveTransferAsync(transactionDate);
            return;
        }

        // Text typed in the tag field but not added yet counts as Enter; if it is not valid, nothing is saved.
        if (_tagAgent is not null && _tagsLoaded && TagsField.HasPendingText && !TagsField.Commit())
            return;

        var category = _categoryAgent is null
            ? (Ok: true, Id: CategoryField.SelectedItem?.Id)
            : await ResolveAsync(CategoryField, "category", "Categories", async name =>
            {
                var created = new Category { Id = Guid.CreateVersion7(), Name = name, ParentId = null };
                return (await _categoryAgent.AddAsync(created)).IsSuccess ? created.Id : null;
            });
        if (!category.Ok) return;

        var kind = IsIncome ? CounterpartyKind.Payer : CounterpartyKind.Payee;
        var counterparty = _counterpartyAgent is null
            ? (Ok: true, Id: CounterpartyField.SelectedItem?.Id)
            : await ResolveAsync(CounterpartyField, IsIncome ? "payer" : "payee", "Counterparties", async name =>
            {
                var created = new Counterparty { Id = Guid.CreateVersion7(), Name = name, Kind = kind };
                return (await _counterpartyAgent.AddAsync(created)).IsSuccess ? created.Id : null;
            });
        if (!counterparty.Ok) return;

        if (_tagAgent is not null && _tagsLoaded)
        {
            foreach (var chip in TagsField.NewChips)
            {
                var created = await _tagAgent.AddAsync(new Tag { Id = chip.Id, Name = chip.Name });
                if (!created.IsSuccess)
                {
                    SaveError = created.Error is InvalidOperationException
                        ? created.Error.Message
                        : $"Failed to create tag \"{chip.Name}\".";
                    return;
                }
                chip.MarkCreated();
            }
        }

        var transaction = new Transaction
        {
            Id                  = _editId ?? Guid.CreateVersion7(),
            AccountId           = _accountId,
            Type                = SelectedType,
            Amount              = amount,
            ConvertedAmount     = amount * ExchangeRate,
            Currency            = SelectedCurrency!,
            AccountCurrencyCode = _accountCurrencyCode,
            ExchangeRate        = ExchangeRate,
            Description         = TrimmedAndCut(Description, Transaction.MaxDescriptionLength),
            Note                = TrimmedAndCut(Note, Transaction.MaxNoteLength),
            Color               = Color,
            CategoryId          = category.Id,
            CounterpartyId      = counterparty.Id,
            TagIds              = _tagsLoaded ? TagsField.TagIds : _editTagIds,
            IsDebit             = SelectedType == TransactionType.Expense,
            TransactionDate     = transactionDate,
            CreatedAt           = _originalCreatedAt,
            UpdatedAt           = DateTimeOffset.UtcNow,
            IsImported          = _editIsImported,
            ImportedAt          = _editImportedAt,
        };

        var result = _editId.HasValue
            ? await _transactionAgent.UpdateAsync(transaction)
            : await _transactionAgent.AddAsync(transaction);

        if (result.IsSuccess)
        {
            IsSaved = true;
            _onClose();
        }
        else
        {
            SaveError = "Failed to save transaction. Please try again.";
        }
    }

    /// <summary>
    /// What is stored of a text: without the spaces around it, null when there is nothing else, and no longer than
    /// <paramref name="maxLength"/>. The fields do not let the user type more; this is for a text that was stored when the limit
    /// was higher (it is cut, and the field said so when the transaction was opened). An emoji is never cut in two.
    /// </summary>
    private static string? TrimmedAndCut(string? text, int maxLength) =>
        string.IsNullOrWhiteSpace(text) ? null : FieldLimit.Cut(text.Trim(), maxLength);

    /// <summary>
    /// Stores a transfer as two linked legs, each in the currency of its own account: a debit on the source account
    /// for the source amount and a credit on the target account for the target amount. Both legs hold the rate.
    /// </summary>
    private async Task SaveTransferAsync(DateTimeOffset transactionDate)
    {
        var source       = SourceAccount!;
        var target       = TargetAccount!;
        var sourceAmount = AmountOrZero(AmountText);
        var targetAmount = HasTwoAmounts ? AmountOrZero(TargetAmountText) : sourceAmount;
        var rate         = HasTwoAmounts ? ExchangeRate : 1m;
        var now          = DateTimeOffset.UtcNow;
        var description  = TrimmedAndCut(Description, Transaction.MaxDescriptionLength);
        var note         = TrimmedAndCut(Note, Transaction.MaxNoteLength);

        Transaction Leg(Transaction? existing, AccountPickerItem account, bool isDebit, decimal amount) => new()
        {
            Id                  = existing?.Id ?? Guid.CreateVersion7(),
            AccountId           = account.Id,
            Type                = TransactionType.Transfer,
            Amount              = amount,
            ConvertedAmount     = amount,
            Currency            = AvailableCurrencies.FirstOrDefault(c => c.Code == account.CurrencyCode)
                                  ?? new Currency { Code = account.CurrencyCode, Name = account.CurrencyCode },
            AccountCurrencyCode = account.CurrencyCode,
            ExchangeRate        = rate,
            Description         = description,
            Note                = note,
            Color               = Color,
            IsDebit             = isDebit,
            TransactionDate     = transactionDate,
            CreatedAt           = existing?.CreatedAt ?? now,
            UpdatedAt           = now,
        };

        var debit  = Leg(_editDebit,  source, isDebit: true,  sourceAmount);
        var credit = Leg(_editCredit, target, isDebit: false, targetAmount);

        var result = IsEditMode
            ? await _transactionAgent.UpdateTransferAsync(debit, credit)
            : await _transactionAgent.AddTransferAsync(debit, credit);

        if (result.IsSuccess)
        {
            IsSaved = true;
            _onClose();
        }
        else
            SaveError = result.Error is InvalidOperationException
                ? result.Error.Message
                : "Failed to save the transfer. Please try again.";
    }

    /// <summary>
    /// Finds the id for what is in the field: the picked entry, an existing one with the typed name, or a new one
    /// created by <paramref name="createAsync"/>. A name that belongs to an archived entry is rejected.
    /// </summary>
    private async Task<(bool Ok, Guid? Id)> ResolveAsync<TItem>(
        SuggestionFieldViewModel<TItem> field, string noun, string managedIn, Func<string, Task<Guid?>> createAsync)
        where TItem : class, ISuggestionItem
    {
        if (field.SelectedItem is { } picked)
            return (true, picked.Id);
        if (string.IsNullOrWhiteSpace(field.Text))
            return (true, null);

        var trimmed = field.Text.Trim();
        if (field.FindByName(trimmed) is { } existing)
            return (true, existing.Id);

        if (field.IsArchivedName(trimmed))
        {
            SaveError = $"A {noun} named \"{trimmed}\" is archived. Restore it in {managedIn} first.";
            return (false, null);
        }

        var id = await createAsync(trimmed);
        if (id is null)
        {
            SaveError = $"Failed to create {noun}.";
            return (false, null);
        }
        return (true, id);
    }

    [RelayCommand]
    private void Cancel() => _onClose();
}
