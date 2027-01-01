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
/// currency than the account's: it comes with the exchange rate, and the account gets the amount converted with it. It reads what it offers
/// when <see cref="LoadCommand"/> runs.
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

    private readonly List<SuggestionItem> _payeeItems = [];
    private readonly List<SuggestionItem> _payerItems = [];
    private IReadOnlyList<string>         _payeeArchivedNames = [];
    private IReadOnlyList<string>         _payerArchivedNames = [];
    private bool                          _counterpartiesLoaded;
    private string?                       _originalSnapshot;

    /// <summary>Whether the form can edit the transaction: an income or an expense, in any currency (a balance adjustment is not edited).</summary>
    public static bool CanEdit(Transaction transaction) =>
        transaction.Type is TransactionType.Income or TransactionType.Expense && transaction.LinkedTransactionId is null;

    /// <param name="accountCurrencyCode">The currency of the account: its balance is in it, and an amount in another currency is converted to it.</param>
    /// <param name="onSaved">Called when the transaction was saved; the form is closed then.</param>
    /// <param name="onCancel">Called when the form is cancelled.</param>
    /// <param name="editTransaction">The transaction to edit (see <see cref="CanEdit"/>); null to add a new one.</param>
    /// <param name="onDeleted">Called when the edited transaction was deleted; the form is closed then.</param>
    public TransactionEditorViewModel(
        Guid accountId, string accountCurrencyCode, ITransactionAgent transactionAgent, ICategoryAgent categoryAgent,
        ICounterpartyAgent counterpartyAgent, ITagAgent tagAgent, ICurrencyAgent currencyAgent, Action onSaved, Action onCancel,
        Transaction? editTransaction = null, Action? onDeleted = null)
    {
        if (editTransaction is not null && !CanEdit(editTransaction))
            throw new ArgumentException("Only an income or an expense can be edited.", nameof(editTransaction));

        _accountId           = accountId;
        _accountCurrencyCode = accountCurrencyCode;
        _transactionAgent    = transactionAgent;
        _categoryAgent       = categoryAgent;
        _counterpartyAgent   = counterpartyAgent;
        _tagAgent            = tagAgent;
        _currencyAgent       = currencyAgent;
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

        if (editTransaction is not null)
        {
            SelectedType = editTransaction.Type;
            AmountText   = editTransaction.Amount.ToString("F2", CultureInfo.InvariantCulture);
            ExchangeRateText = FormatRate(editTransaction.ExchangeRate);
            Description  = editTransaction.Description ?? string.Empty;
            Note         = editTransaction.Note ?? string.Empty;
        }

        CategoryField.PropertyChanged     += (_, _) => SaveCommand.NotifyCanExecuteChanged();
        CounterpartyField.PropertyChanged += (_, _) => SaveCommand.NotifyCanExecuteChanged();
        TagsField.Changed                 += (_, _) => SaveCommand.NotifyCanExecuteChanged();
    }

    public bool   IsEditMode => _edit is not null;
    public string Title      => IsEditMode ? "Edit Transaction" : "New Transaction";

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
    [NotifyPropertyChangedFor(nameof(ExchangeRateError))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateHint))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial Currency? SelectedCurrency { get; set; }

    /// <summary>The amount is in another currency than the account's: it has an exchange rate.</summary>
    public bool IsForeign =>
        SelectedCurrency is not null && !string.Equals(SelectedCurrency.Code, _accountCurrencyCode, StringComparison.OrdinalIgnoreCase);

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
        !IsForeign ? 1m : AmountInput.TryRead(ExchangeRateText, out var rate) && rate > 0 ? rate : 0m;

    /// <summary>What is wrong with the rate as typed; null when it is fine or the amount is in the currency of the account.</summary>
    public string? ExchangeRateError => IsForeign && ExchangeRate <= 0 ? "Enter a valid exchange rate." : null;

    /// <summary>The rate in words ("1 EUR = 0.9400 CHF"); null while it is no rate or the amount is in the currency of the account.</summary>
    public string? ExchangeRateHint =>
        IsForeign && ExchangeRate > 0 ? $"1 {SelectedCurrency!.Code} = {ExchangeRate.ToString("0.####", CultureInfo.InvariantCulture)} {_accountCurrencyCode}" : null;

    /// <summary>What the account gets: the amount converted with the rate ("94.00 CHF"); null while there is nothing to convert.</summary>
    public string? AccountAmountDisplay =>
        IsForeign && AmountInput.TryRead(AmountText, out var amount) && amount > 0 && ExchangeRate > 0
            ? $"{(amount * ExchangeRate).ToString("N2", CultureInfo.CurrentCulture)} {_accountCurrencyCode}"
            : null;

    private static string FormatRate(decimal rate) => rate.ToString("0.0000########################", CultureInfo.InvariantCulture);

    partial void OnSelectedCurrencyChanged(Currency? value)
    {
        // an amount in the currency of the account has no rate of its own
        if (!IsForeign)
            ExchangeRateText = FormatRate(1m);
    }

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
    [NotifyPropertyChangedFor(nameof(CounterpartyLabel))]
    public partial TransactionType SelectedType { get; private set; } = TransactionType.Expense;

    public bool IsIncome  => SelectedType == TransactionType.Income;
    public bool IsExpense => SelectedType == TransactionType.Expense;

    /// <summary>What the counterparty field is called: the payer of an income, the payee of an expense.</summary>
    public string CounterpartyLabel => IsIncome ? "Payer" : "Payee";

    /// <summary>The amount as typed (a comma or a dot is the decimal separator).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(AmountError))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial string AmountText { get; set; } = string.Empty;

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

    [RelayCommand]
    private void SelectIncome() => SelectedType = TransactionType.Income;

    [RelayCommand]
    private void SelectExpense() => SelectedType = TransactionType.Expense;

    partial void OnSelectedTypeChanged(TransactionType value)
    {
        if (_counterpartiesLoaded)
            ApplyCounterpartyKind();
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
            Description.Trim(), Note.Trim(), CategoryField.Key, CounterpartyField.Key, TagsField.Key);
    }

    private bool IsValid() =>
        AmountInput.TryRead(AmountText, out var amount) && amount > 0
        && SelectedCurrency is not null && (!IsForeign || ExchangeRate > 0)
        && Date.HasValue
        && Time is { } time && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);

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
        DeleteDialog = new DeleteTransactionViewModel(
            _transactionAgent, _edit!, _accountCurrencyCode,
            onDeleted: () =>
            {
                DeleteDialog = null;
                _onDeleted?.Invoke();
            },
            onCancel: () => DeleteDialog = null);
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
