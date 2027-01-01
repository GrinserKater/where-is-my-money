using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// The form of an income or an expense of an account, to add one or to edit one, with the rules of the desktop app: the amount is greater
/// than 0, the category and the counterparty are picked or typed (a name that does not exist makes a new one, the name of an archived one
/// is refused), a transaction has at most 5 tags, and an edited transaction keeps what the form does not show. The amount may be in another
/// currency than the account's: it comes with the exchange rate, and the account gets the amount converted with it. The form also makes
/// a transfer between two accounts (with two amounts and a rate when their currencies differ) and edits one. It reads what it offers when
/// <see cref="LoadCommand"/> runs.
/// </summary>
public partial class TransactionEditorViewModel : ViewModelBase, IBackHandler
{
    private readonly Guid                _accountId;
    private readonly string              _accountCurrencyCode;
    private readonly ITransactionAgent   _transactionAgent;
    private readonly ICategoryAgent      _categoryAgent;
    private readonly ICounterpartyAgent  _counterpartyAgent;
    private readonly ITagAgent           _tagAgent;
    private readonly ICurrencyAgent      _currencyAgent;
    private readonly Action              _onSaved;
    private readonly Action              _onCancel;
    private readonly Action?             _onDeleted;
    private readonly Transaction?        _edit;

    private readonly IReadOnlyList<AccountChoice> _accounts;
    private readonly Transaction?        _editDebit;
    private readonly Transaction?        _editCredit;
    private readonly bool                _isEditingTransfer;
    private TransactionType              _typeBeforeTransfer = TransactionType.Expense;
    private bool                         _syncingAmounts;

    private readonly List<SuggestionItem> _payeeItems = [];
    private readonly List<SuggestionItem> _payerItems = [];
    private IReadOnlyList<string>         _payeeArchivedNames = [];
    private IReadOnlyList<string>         _payerArchivedNames = [];
    private bool                          _counterpartiesLoaded;
    private string?                       _originalSnapshot;

    /// <summary>Whether the form can edit the transaction: an income or an expense, in any currency, or a leg of a transfer (a balance adjustment is not edited).</summary>
    public static bool CanEdit(Transaction transaction) =>
        (transaction.Type is TransactionType.Income or TransactionType.Expense && transaction.LinkedTransactionId is null)
        || (transaction.Type == TransactionType.Transfer && transaction.LinkedTransactionId is not null);

    /// <param name="accountCurrencyCode">The currency of the account: its balance is in it, and an amount in another currency is converted to it.</param>
    /// <param name="onSaved">Called when the transaction was saved; the form is closed then.</param>
    /// <param name="onCancel">Called when the form is cancelled.</param>
    /// <param name="accounts">The accounts a transfer can go between.</param>
    /// <param name="editTransaction">The transaction to edit (see <see cref="CanEdit"/>); null to add a new one. For a transfer: the leg that was opened.</param>
    /// <param name="onDeleted">Called when the edited transaction was deleted; the form is closed then.</param>
    /// <param name="editOtherLeg">For an edited transfer: its other leg.</param>
    public TransactionEditorViewModel(
        Guid accountId, string accountCurrencyCode, ITransactionAgent transactionAgent, ICategoryAgent categoryAgent,
        ICounterpartyAgent counterpartyAgent, ITagAgent tagAgent, ICurrencyAgent currencyAgent, IReadOnlyList<AccountChoice> accounts,
        Action onSaved, Action onCancel, Transaction? editTransaction = null, Action? onDeleted = null, Transaction? editOtherLeg = null)
    {
        if (editTransaction is not null && !CanEdit(editTransaction))
            throw new ArgumentException("Only an income, an expense or a transfer can be edited.", nameof(editTransaction));
        _isEditingTransfer = editTransaction?.Type == TransactionType.Transfer;
        if (_isEditingTransfer && (editOtherLeg is null || editOtherLeg.IsDebit == editTransaction!.IsDebit))
            throw new ArgumentException("A transfer is edited with its other leg.", nameof(editOtherLeg));

        _accountId           = accountId;
        _accountCurrencyCode = accountCurrencyCode;
        _transactionAgent    = transactionAgent;
        _categoryAgent       = categoryAgent;
        _counterpartyAgent   = counterpartyAgent;
        _tagAgent            = tagAgent;
        _currencyAgent       = currencyAgent;
        _accounts            = accounts;
        _onSaved             = onSaved;
        _onCancel            = onCancel;
        _onDeleted           = onDeleted;
        _edit                = editTransaction;

        CategoryField     = new SuggestionFieldViewModel(Category.MaxNameLength);
        CounterpartyField = new SuggestionFieldViewModel(Counterparty.MaxNameLength);
        TagsField         = new TagsFieldViewModel();

        var moment = editTransaction?.TransactionDate.ToLocalTime() ?? DateTimeOffset.Now;
        Date = moment;
        Time = new TimeSpan(moment.Hour, moment.Minute, 0);

        if (_isEditingTransfer)
        {
            // the form shows the transfer as a whole, whichever of its two legs was opened
            (_editDebit, _editCredit) = editTransaction!.IsDebit ? (editTransaction, editOtherLeg) : (editOtherLeg, editTransaction);
        }

        if (editTransaction is not null)
        {
            SelectedType = editTransaction.Type;
            AmountText   = editTransaction.Amount.ToString("F2", CultureInfo.InvariantCulture);
            ExchangeRateText = FormatRate(editTransaction.ExchangeRate);
            Description  = editTransaction.Description ?? string.Empty;
            Note         = editTransaction.Note ?? string.Empty;
        }

        LoadAccounts();

        CategoryField.PropertyChanged     += (_, _) => SaveCommand.NotifyCanExecuteChanged();
        CounterpartyField.PropertyChanged += (_, _) => SaveCommand.NotifyCanExecuteChanged();
        TagsField.Changed                 += (_, _) => SaveCommand.NotifyCanExecuteChanged();
    }

    public bool   IsEditMode => _edit is not null;
    public string Title      => !IsEditMode ? "New Transaction" : _isEditingTransfer ? "Edit Transfer" : "Edit Transaction";

    /// <summary>The currency of the account.</summary>
    public string AccountCurrencyCode => _accountCurrencyCode;

    /// <summary>The currency of the amount: the one that is chosen (the one of the account until the currencies are read).</summary>
    public string CurrencyCode => SelectedCurrency?.Code ?? _accountCurrencyCode;

    /// <summary>The currencies to choose from; empty until the form is loaded.</summary>
    public ObservableCollection<Currency> AvailableCurrencies { get; } = [];

    /// <summary>The currency of the amount.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(CurrencyCode))]
    [NotifyPropertyChangedFor(nameof(IsForeign))]
    [NotifyPropertyChangedFor(nameof(IsRateUsed))]
    [NotifyPropertyChangedFor(nameof(ExchangeRate))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateError))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial Currency? SelectedCurrency { get; set; }

    /// <summary>The amount of an income or an expense is in another currency than the account's: it has an exchange rate.</summary>
    public bool IsForeign =>
        !IsTransfer && SelectedCurrency is not null && !string.Equals(SelectedCurrency.Code, _accountCurrencyCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>The form asks for a rate: for an amount in another currency, and for a transfer between accounts in two currencies.</summary>
    public bool IsRateUsed => IsTransfer ? HasTwoAmounts : IsForeign;

    /// <summary>The rate as typed: how many units of the currency of the account one unit of the chosen currency is worth (a comma or a dot is the decimal separator).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(ExchangeRate))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateError))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial string ExchangeRateText { get; set; } = FormatRate(1m);

    /// <summary>The rate; 0 while the text is no rate (a number greater than 0). An amount in the currency of the account has the rate 1.</summary>
    public decimal ExchangeRate =>
        !IsRateUsed ? 1m : AmountInput.TryRead(ExchangeRateText, out var rate) && rate > 0 ? rate : 0m;

    /// <summary>What is wrong with the rate as typed; null when it is fine or there is no rate.</summary>
    public string? ExchangeRateError => IsRateUsed && ExchangeRate <= 0 ? "Enter a valid exchange rate." : null;

    /// <summary>The rate in words ("1 EUR = 0.94 CHF"; for a transfer: source currency = rate target currency); null while it is no rate or there is none.</summary>
    public string? ExchangeRateHint =>
        !IsRateUsed || ExchangeRate <= 0 ? null
        : IsTransfer ? $"1 {SourceAccount!.CurrencyCode} = {ExchangeRate.ToString("0.####", CultureInfo.InvariantCulture)} {TargetAccount!.CurrencyCode}"
        : $"1 {SelectedCurrency!.Code} = {ExchangeRate.ToString("0.####", CultureInfo.InvariantCulture)} {_accountCurrencyCode}";

    /// <summary>What the account gets: the amount converted with the rate ("94.00 CHF"); null while there is nothing to convert.</summary>
    public string? AccountAmountDisplay =>
        IsForeign && AmountInput.TryRead(AmountText, out var amount) && amount > 0 && ExchangeRate > 0
            ? $"{(amount * ExchangeRate).ToString("N2", CultureInfo.CurrentCulture)} {_accountCurrencyCode}"
            : null;

    private static string FormatRate(decimal rate) => rate.ToString("0.0000########################", CultureInfo.InvariantCulture);

    partial void OnSelectedCurrencyChanged(Currency? value)
    {
        // an amount in the currency of the account has no rate of its own (the currency of a transfer follows its source account)
        if (!IsTransfer && !IsForeign)
            ExchangeRateText = FormatRate(1m);
    }

    partial void OnExchangeRateTextChanged(string value) => RecalculateTargetAmount();

    /// <summary>The category: suggestions from the categories; a new name makes a new (top-level) category when the transaction is saved.</summary>
    public SuggestionFieldViewModel CategoryField { get; }

    /// <summary>The payee of an expense or the payer of an income; the list changes with the type.</summary>
    public SuggestionFieldViewModel CounterpartyField { get; }

    /// <summary>The tags of the transaction: chips plus a field for adding more.</summary>
    public TagsFieldViewModel TagsField { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(IsIncome))]
    [NotifyPropertyChangedFor(nameof(IsExpense))]
    [NotifyPropertyChangedFor(nameof(IsTransfer))]
    [NotifyPropertyChangedFor(nameof(CounterpartyLabel))]
    [NotifyPropertyChangedFor(nameof(IsForeign))]
    [NotifyPropertyChangedFor(nameof(IsRateUsed))]
    [NotifyPropertyChangedFor(nameof(HasTwoAmounts))]
    [NotifyPropertyChangedFor(nameof(ExchangeRate))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateError))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    [NotifyPropertyChangedFor(nameof(AmountLabel))]
    [NotifyPropertyChangedFor(nameof(TargetAmountError))]
    public partial TransactionType SelectedType { get; private set; } = TransactionType.Expense;

    public bool IsIncome   => SelectedType == TransactionType.Income;
    public bool IsExpense  => SelectedType == TransactionType.Expense;
    public bool IsTransfer => SelectedType == TransactionType.Transfer;

    /// <summary>What the counterparty field is called: the payer of an income, the payee of an expense.</summary>
    public string CounterpartyLabel => IsIncome ? "Payer" : "Payee";

    /// <summary>The amount as typed (a comma or a dot is the decimal separator).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(AmountError))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial string AmountText { get; set; } = string.Empty;

    public string AmountLabel => IsTransfer && SourceAccount is not null ? $"Amount ({SourceAccount.CurrencyCode})" : "Amount";

    /// <summary>The amount that arrives on the target account, as typed; shown when the currencies of the two accounts differ.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(TargetAmountError))]
    public partial string TargetAmountText { get; set; } = string.Empty;

    public string TargetAmountLabel => TargetAccount is not null ? $"Amount ({TargetAccount.CurrencyCode})" : "Amount";

    /// <summary>What is wrong with the amount that arrives, as typed; null when it is fine or not typed yet.</summary>
    public string? TargetAmountError =>
        !HasTwoAmounts || string.IsNullOrWhiteSpace(TargetAmountText) ? null
        : !AmountInput.TryRead(TargetAmountText, out var amount) ? "Enter a valid amount."
        : amount <= 0 ? "Enter an amount greater than 0."
        : null;

    /// <summary>The accounts a transfer can start from or end on.</summary>
    public ObservableCollection<AccountChoice> AvailableAccounts { get; } = [];

    /// <summary>The accounts a transfer can end on: the available accounts without the source account.</summary>
    public ObservableCollection<AccountChoice> TargetAccounts { get; } = [];

    /// <summary>The account the money of a transfer leaves.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(HasTwoAmounts))]
    [NotifyPropertyChangedFor(nameof(IsRateUsed))]
    [NotifyPropertyChangedFor(nameof(ExchangeRate))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateError))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    [NotifyPropertyChangedFor(nameof(AmountLabel))]
    [NotifyPropertyChangedFor(nameof(TargetAmountError))]
    public partial AccountChoice? SourceAccount { get; set; }

    /// <summary>The account the money of a transfer arrives on.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(HasTwoAmounts))]
    [NotifyPropertyChangedFor(nameof(IsRateUsed))]
    [NotifyPropertyChangedFor(nameof(ExchangeRate))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateError))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    [NotifyPropertyChangedFor(nameof(TargetAmountLabel))]
    [NotifyPropertyChangedFor(nameof(TargetAmountError))]
    public partial AccountChoice? TargetAccount { get; set; }

    /// <summary>A transfer between accounts in different currencies has a source and a target amount.</summary>
    public bool HasTwoAmounts =>
        IsTransfer && SourceAccount is not null && TargetAccount is not null
        && !string.Equals(SourceAccount.CurrencyCode, TargetAccount.CurrencyCode, StringComparison.OrdinalIgnoreCase);

    /// <summary>What is wrong with the amount as typed; null when it is fine or not typed yet.</summary>
    public string? AmountError =>
        string.IsNullOrWhiteSpace(AmountText) ? null
        : !AmountInput.TryRead(AmountText, out var amount) ? "Enter a valid amount."
        : amount <= 0 ? "Enter an amount greater than 0."
        : null;

    /// <summary>The day of the transaction (the time of day is in <see cref="Time"/>).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial DateTimeOffset? Date { get; set; }

    /// <summary>The time of day of the transaction, to the minute.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial TimeSpan? Time { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(DescriptionMessage))]
    public partial string Description { get; set; } = string.Empty;

    public string? DescriptionMessage => FieldLimit.Message(Description.Trim().Length, Transaction.MaxDescriptionLength);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(NoteMessage))]
    public partial string Note { get; set; } = string.Empty;

    public string? NoteMessage => FieldLimit.Message(Note.Trim().Length, Transaction.MaxNoteLength);

    /// <summary>The categories, the counterparties and the tags were read, so the form can be filled in and saved.</summary>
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
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial bool IsSaving { get; private set; }

    // The type of an existing transaction cannot change between a plain one and a transfer: a transfer's direction follows from its accounts,
    // and a plain transaction has only one account.
    private bool CanChooseIncomeOrExpense() => !_isEditingTransfer;
    private bool CanChooseTransfer()        => !IsEditMode;

    [RelayCommand(CanExecute = nameof(CanChooseIncomeOrExpense))]
    private void SelectIncome() => SelectedType = TransactionType.Income;

    [RelayCommand(CanExecute = nameof(CanChooseIncomeOrExpense))]
    private void SelectExpense() => SelectedType = TransactionType.Expense;

    [RelayCommand(CanExecute = nameof(CanChooseTransfer))]
    private void SelectTransfer() => SelectedType = TransactionType.Transfer;

    partial void OnSelectedTypeChanged(TransactionType oldValue, TransactionType newValue)
    {
        // Income and expense have separate lists of payees and payers, so changing between them empties the field. A transfer only hides
        // the field: going back to the type it came from keeps what was typed.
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
            // back to a plain transaction: the currency is the account's again
            SelectedCurrency = AvailableCurrencies.FirstOrDefault(c => string.Equals(c.Code, _accountCurrencyCode, StringComparison.OrdinalIgnoreCase))
                               ?? SelectedCurrency;
            ExchangeRateText = FormatRate(1m);
        }
    }

    // ── The accounts and the amounts of a transfer ──────────────────────────────────────
    // Editing the amount that leaves, or the rate, works out the amount that arrives; editing the amount that arrives works out the amount that
    // leaves (the rate stays). All amounts are rounded to two decimals.

    partial void OnAmountTextChanged(string value) => RecalculateTargetAmount();

    partial void OnTargetAmountTextChanged(string value) => RecalculateSourceAmount();

    partial void OnSourceAccountChanged(AccountChoice? oldValue, AccountChoice? newValue)
    {
        UpdateTargetAccounts(oldValue, newValue);
        SyncTransferCurrency();
        ResetTransferRateWhenNotConverting();
        RecalculateTargetAmount();
    }

    partial void OnTargetAccountChanged(AccountChoice? value)
    {
        ResetTransferRateWhenNotConverting();
        RecalculateTargetAmount();
    }

    /// <summary>A transfer between accounts of the same currency has no rate.</summary>
    private void ResetTransferRateWhenNotConverting()
    {
        if (IsTransfer && !HasTwoAmounts)
            ExchangeRateText = FormatRate(1m);
    }

    private void RecalculateTargetAmount()
    {
        if (_syncingAmounts || !IsTransfer)
            return;

        _syncingAmounts = true;
        try
        {
            if (!HasTwoAmounts)
                TargetAmountText = AmountText;
            else
                TargetAmountText = AmountInput.TryRead(AmountText, out var source) && TransferAmounts.TargetFrom(source, ExchangeRate) is { } target
                    ? TransferAmounts.Format(target)
                    : string.Empty;
        }
        finally
        {
            _syncingAmounts = false;
        }
    }

    private void RecalculateSourceAmount()
    {
        if (_syncingAmounts || !IsTransfer || !HasTwoAmounts)
            return;

        _syncingAmounts = true;
        try
        {
            AmountText = AmountInput.TryRead(TargetAmountText, out var target) && TransferAmounts.SourceFrom(target, ExchangeRate) is { } source
                ? TransferAmounts.Format(source)
                : string.Empty;
        }
        finally
        {
            _syncingAmounts = false;
        }
    }

    /// <summary>The currency of a transfer's main amount is the currency of the source account.</summary>
    private void SyncTransferCurrency()
    {
        if (IsTransfer && SourceAccount is not null)
            SelectedCurrency = CurrencyOf(SourceAccount.CurrencyCode);
    }

    /// <summary>The target list offers every account except the source; choosing the current target as the source empties the target.</summary>
    private void UpdateTargetAccounts(AccountChoice? oldSource, AccountChoice? newSource)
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

    /// <summary>Fills the account lists (the accounts that are not archived, and the ones of the edited transfer) and picks the defaults.</summary>
    private void LoadAccounts()
    {
        var keep = new HashSet<Guid>();
        if (_editDebit is not null)  keep.Add(_editDebit.AccountId);
        if (_editCredit is not null) keep.Add(_editCredit.AccountId);

        foreach (var account in _accounts
                     .Where(a => !a.IsArchived || keep.Contains(a.Id))
                     .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
        {
            AvailableAccounts.Add(account);
            TargetAccounts.Add(account);
        }

        if (_isEditingTransfer)
        {
            SourceAccount = AvailableAccounts.FirstOrDefault(a => a.Id == _editDebit!.AccountId);
            TargetAccount = AvailableAccounts.FirstOrDefault(a => a.Id == _editCredit!.AccountId);

            // Setting the accounts worked the amounts out again: put back exactly what the transfer was saved with.
            var sourceAmount = _editDebit!.ConvertedAmount;
            var targetAmount = _editCredit!.ConvertedAmount;
            _syncingAmounts = true;
            try
            {
                AmountText       = TransferAmounts.Format(sourceAmount);
                TargetAmountText = TransferAmounts.Format(targetAmount);
                ExchangeRateText = HasTwoAmounts ? FormatRate(TransferAmounts.RateOf(_editDebit, sourceAmount, targetAmount)) : FormatRate(1m);
            }
            finally
            {
                _syncingAmounts = false;
            }
        }
        else
        {
            SourceAccount = AvailableAccounts.FirstOrDefault(a => a.Id == _accountId);
        }
    }

    /// <summary>Reads the categories, the counterparties and the tags.</summary>
    [RelayCommand]
    private async Task Load()
    {
        LoadError = null;
        IsLoaded  = false;

        var categories     = await _categoryAgent.FetchAllAsync();
        var counterparties = await _counterpartyAgent.FetchAllAsync();
        var tags           = await _tagAgent.FetchAllAsync();
        var currencies     = await _currencyAgent.FetchAllCurrenciesAsync();
        if (!categories.IsSuccess || !counterparties.IsSuccess || !tags.IsSuccess || !currencies.IsSuccess)
        {
            LoadError = "Failed to read the data. Please try again.";
            return;
        }

        var allCategories = categories.Value!;
        var parentNames   = allCategories.ToDictionary(c => c.Id, c => c.Name);
        var categoryItems = allCategories
            .Where(c => !c.IsArchived || c.Id == _edit?.CategoryId)
            .Select(c => new SuggestionItem(
                c.Id, c.Name, c.ParentId is { } parentId ? parentNames.GetValueOrDefault(parentId) : null, c.IsArchived))
            .OrderBy(c => c.ParentName ?? c.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.ParentName is null ? 0 : 1)   // a parent comes before its children
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        CategoryField.SetItems(categoryItems, allCategories.Where(c => c.IsArchived && c.ParentId is null).Select(c => c.Name));
        if (_edit?.CategoryId is { } categoryId)
            CategoryField.Select(categoryItems.FirstOrDefault(c => c.Id == categoryId));

        (var payees, _payeeArchivedNames) = CounterpartyItems(counterparties.Value!, CounterpartyKind.Payee);
        (var payers, _payerArchivedNames) = CounterpartyItems(counterparties.Value!, CounterpartyKind.Payer);
        _payeeItems.Clear();
        _payeeItems.AddRange(payees);
        _payerItems.Clear();
        _payerItems.AddRange(payers);
        _counterpartiesLoaded = true;
        ApplyCounterpartyKind();

        TagsField.Load(tags.Value!, _edit?.TagIds ?? []);

        AvailableCurrencies.Clear();
        foreach (var currency in currencies.Value!)
            AvailableCurrencies.Add(currency);
        SelectedCurrency = CurrencyOf(_edit?.Currency.Code ?? _accountCurrencyCode);
        SyncTransferCurrency();

        IsLoaded          = true;
        _originalSnapshot = Snapshot();
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The currency with this code from the list (one that is not on it is put on it, so that the form can show it).</summary>
    private Currency CurrencyOf(string code)
    {
        var found = AvailableCurrencies.FirstOrDefault(c => string.Equals(c.Code, code, StringComparison.OrdinalIgnoreCase));
        if (found is not null)
            return found;

        var made = new Currency { Code = code, Name = code };
        AvailableCurrencies.Add(made);
        return made;
    }

    private (List<SuggestionItem> Items, IReadOnlyList<string> ArchivedNames) CounterpartyItems(
        IReadOnlyList<Counterparty> all, CounterpartyKind kind)
    {
        var ofKind = all.Where(c => c.Kind == kind).ToList();
        var items = ofKind
            .Where(c => !c.IsArchived || c.Id == _edit?.CounterpartyId)
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(c => new SuggestionItem(c.Id, c.Name, IsArchived: c.IsArchived))
            .ToList();
        return (items, ofKind.Where(c => c.IsArchived).Select(c => c.Name).ToList());
    }

    /// <summary>
    /// Offers the list that matches the type and empties the field (income and expense have separate lists of payers and payees); the type
    /// the transaction was saved with gets its counterparty back.
    /// </summary>
    private void ApplyCounterpartyKind()
    {
        var items = IsIncome ? _payerItems : _payeeItems;
        CounterpartyField.SetItems(items, IsIncome ? _payerArchivedNames : _payeeArchivedNames);
        CounterpartyField.Clear();

        if (_edit is { CounterpartyId: { } originalId } && SelectedType == _edit.Type)
            CounterpartyField.Select(items.FirstOrDefault(i => i.Id == originalId));
    }

    /// <summary>What the form holds, to tell whether an edited transaction was changed.</summary>
    private string Snapshot()
    {
        AmountInput.TryRead(AmountText, out var amount);
        return string.Join(
            "\u001f",
            SelectedType, amount.ToString(CultureInfo.InvariantCulture), SelectedCurrency?.Code, ExchangeRate.ToString(CultureInfo.InvariantCulture),
            Date?.Date.ToString("O", CultureInfo.InvariantCulture), Time,
            Description.Trim(), Note.Trim(),
            IsTransfer ? null : CategoryField.Key, IsTransfer ? null : CounterpartyField.Key, IsTransfer ? null : TagsField.Key,
            IsTransfer ? SourceAccount?.Id : null, IsTransfer ? TargetAccount?.Id : null,
            IsTransfer && HasTwoAmounts && AmountInput.TryRead(TargetAmountText, out var target) ? target.ToString(CultureInfo.InvariantCulture) : null);
    }

    private bool IsValid() =>
        AmountInput.TryRead(AmountText, out var amount) && amount > 0
        && (IsTransfer ? IsTransferComplete() : SelectedCurrency is not null && (!IsForeign || ExchangeRate > 0))
        && Date.HasValue
        && Time is { } time && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);

    private bool IsTransferComplete() =>
        SourceAccount is not null && TargetAccount is not null && SourceAccount.Id != TargetAccount.Id
        && (!HasTwoAmounts || (ExchangeRate > 0 && AmountInput.TryRead(TargetAmountText, out var target) && target > 0));

    private bool CanSave() =>
        IsLoaded && !IsSaving && IsValid() && (!IsEditMode || Snapshot() != _originalSnapshot);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        SaveError = null;
        AmountInput.TryRead(AmountText, out var amount);

        DateTimeOffset moment;
        try
        {
            moment = TransactionTime.Compose(Date!.Value.Date, Time!.Value.Hours, Time.Value.Minutes, TimeZoneInfo.Local);
        }
        catch (ArgumentException)
        {
            SaveError = "Invalid date or time.";
            return;
        }

        // A transfer has no category, counterparty or tags: whatever was typed there is never stored.
        if (IsTransfer)
        {
            await SaveTransferAsync(moment);
            return;
        }

        // Text typed in the tag field but not added yet counts as Enter; if it is not valid, nothing is saved.
        if (TagsField.HasPendingText && !TagsField.Commit())
            return;

        IsSaving = true;
        try
        {
            var category = await ResolveAsync(CategoryField, "category", "Categories", Category.MaxNameLength, async name =>
            {
                var created = new Category { Id = Guid.CreateVersion7(), Name = name, ParentId = null };
                return (await _categoryAgent.AddAsync(created)).IsSuccess ? new SuggestionItem(created.Id, created.Name) : null;
            }, null);
            if (!category.Ok) return;

            var kind = IsIncome ? CounterpartyKind.Payer : CounterpartyKind.Payee;
            var counterparty = await ResolveAsync(CounterpartyField, IsIncome ? "payer" : "payee", "Counterparties", Counterparty.MaxNameLength, async name =>
            {
                var created = new Counterparty { Id = Guid.CreateVersion7(), Name = name, Kind = kind };
                return (await _counterpartyAgent.AddAsync(created)).IsSuccess ? new SuggestionItem(created.Id, created.Name) : null;
            }, IsIncome ? _payerItems : _payeeItems);
            if (!counterparty.Ok) return;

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

            var now = DateTimeOffset.UtcNow;
            // An edited transaction keeps what the form does not show (the colour, where it was imported from, when it was made).
            var transaction = (_edit ?? new Transaction()) with
            {
                Id                  = _edit?.Id ?? Guid.CreateVersion7(),
                AccountId           = _accountId,
                Type                = SelectedType,
                Amount              = amount,
                ConvertedAmount     = amount * ExchangeRate,
                Currency            = SelectedCurrency!,
                AccountCurrencyCode = _accountCurrencyCode,
                ExchangeRate        = ExchangeRate,
                Description         = TrimmedAndCut(Description, Transaction.MaxDescriptionLength),
                Note                = TrimmedAndCut(Note, Transaction.MaxNoteLength),
                Category            = null,
                CategoryId          = category.Id,
                CounterpartyId      = counterparty.Id,
                TagIds              = TagsField.TagIds,
                IsDebit             = SelectedType == TransactionType.Expense,
                TransactionDate     = moment,
                CreatedAt           = _edit?.CreatedAt ?? now,
                UpdatedAt           = now,
            };

            var result = IsEditMode
                ? await _transactionAgent.UpdateAsync(transaction)
                : await _transactionAgent.AddAsync(transaction);
            if (!result.IsSuccess)
            {
                SaveError = "Failed to save transaction. Please try again.";
                return;
            }
        }
        finally
        {
            IsSaving = false;
        }

        _onSaved();
    }

    /// <summary>
    /// Stores a transfer as two linked legs, each in the currency of its own account: a debit on the source account for the amount that leaves
    /// and a credit on the target account for the amount that arrives. Both legs hold the rate.
    /// </summary>
    private async Task SaveTransferAsync(DateTimeOffset moment)
    {
        var source = SourceAccount!;
        var target = TargetAccount!;
        AmountInput.TryRead(AmountText, out var sourceAmount);
        var targetAmount = sourceAmount;
        if (HasTwoAmounts)
            AmountInput.TryRead(TargetAmountText, out targetAmount);
        var rate = HasTwoAmounts ? ExchangeRate : 1m;
        var now  = DateTimeOffset.UtcNow;
        var description = TrimmedAndCut(Description, Transaction.MaxDescriptionLength);
        var note        = TrimmedAndCut(Note, Transaction.MaxNoteLength);

        Transaction Leg(Transaction? existing, AccountChoice account, bool isDebit, decimal amount) => (existing ?? new Transaction()) with
        {
            Id                  = existing?.Id ?? Guid.CreateVersion7(),
            AccountId           = account.Id,
            Type                = TransactionType.Transfer,
            Amount              = amount,
            ConvertedAmount     = amount,
            Currency            = CurrencyOf(account.CurrencyCode),
            AccountCurrencyCode = account.CurrencyCode,
            ExchangeRate        = rate,
            Description         = description,
            Note                = note,
            Category            = null,
            CategoryId          = null,
            CounterpartyId      = null,
            TagIds              = [],
            IsDebit             = isDebit,
            TransactionDate     = moment,
            CreatedAt           = existing?.CreatedAt ?? now,
            UpdatedAt           = now,
        };

        var debit  = Leg(_editDebit, source, isDebit: true, sourceAmount);
        var credit = Leg(_editCredit, target, isDebit: false, targetAmount);

        IsSaving = true;
        try
        {
            var result = IsEditMode
                ? await _transactionAgent.UpdateTransferAsync(debit, credit)
                : await _transactionAgent.AddTransferAsync(debit, credit);
            if (!result.IsSuccess)
            {
                SaveError = result.Error is InvalidOperationException
                    ? result.Error.Message
                    : "Failed to save the transfer. Please try again.";
                return;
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

    /// <summary>The question before the edited transaction is deleted; null while it is not asked.</summary>
    [ObservableProperty]
    public partial DeleteTransactionViewModel? DeleteDialog { get; private set; }

    private bool CanDelete() => IsEditMode && !IsSaving;

    /// <summary>The button that deletes the edited transaction: it asks first.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        // for a transfer the question names the account of the other leg (the one that is not the account of the screen)
        string? otherAccountName = null;
        if (_isEditingTransfer)
        {
            var otherAccountId = _editDebit!.AccountId == _accountId ? _editCredit!.AccountId : _editDebit.AccountId;
            otherAccountName = _accounts.FirstOrDefault(a => a.Id == otherAccountId)?.Name;
        }

        DeleteDialog = new DeleteTransactionViewModel(
            _transactionAgent, _edit!, _accountCurrencyCode,
            onDeleted: () =>
            {
                DeleteDialog = null;
                _onDeleted?.Invoke();
            },
            onCancel: () => DeleteDialog = null,
            _isEditingTransfer, otherAccountName);
    }

    /// <summary>"Back" closes the question before a deletion when it is open.</summary>
    public bool TryGoBack()
    {
        if (DeleteDialog is null)
            return false;

        DeleteDialog = null;
        return true;
    }

    /// <summary>What is stored of a text: without the spaces around it, null when there is nothing else, and no longer than <paramref name="max"/>.</summary>
    private static string? TrimmedAndCut(string text, int max) =>
        string.IsNullOrWhiteSpace(text) ? null : FieldLimit.Cut(text.Trim(), max);

    /// <summary>
    /// Finds the id for what is in the field: the picked entry, an existing one with the typed name, or a new one made by
    /// <paramref name="createAsync"/> (it is put on the list, so that a second try does not make it again). The name of an archived entry is
    /// refused.
    /// </summary>
    private async Task<(bool Ok, Guid? Id)> ResolveAsync(
        SuggestionFieldViewModel field, string noun, string managedIn, int maxLength, Func<string, Task<SuggestionItem?>> createAsync,
        List<SuggestionItem>? list)
    {
        if (field.SelectedItem is { } picked)
            return (true, picked.Id);
        if (string.IsNullOrWhiteSpace(field.Text))
            return (true, null);

        var typed = FieldLimit.Cut(field.Text.Trim(), maxLength);
        if (field.FindByName(typed) is { } existing)
            return (true, existing.Id);

        if (field.IsArchivedName(typed))
        {
            SaveError = $"A {noun} named \"{typed}\" is archived. Restore it in {managedIn} first.";
            return (false, null);
        }

        var created = await createAsync(typed);
        if (created is null)
        {
            SaveError = $"Failed to create {noun}.";
            return (false, null);
        }

        list?.Add(created);
        field.Add(created);
        field.Select(created);
        return (true, created.Id);
    }
}
