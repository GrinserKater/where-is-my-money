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
    private readonly Guid?             _editId;
    private readonly string?           _editCurrencyCode;
    private readonly decimal?          _editExchangeRate;
    private readonly Guid?             _editCategoryId;
    private readonly Guid?             _editCounterpartyId;
    private readonly TransactionType   _editType;
    private readonly DateTimeOffset    _originalCreatedAt;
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
    [NotifyPropertyChangedFor(nameof(IsNoColorSelected))]
    public partial string? Color { get; set; }

    public bool IsNoColorSelected => Color is null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(IsExchangeRateEnabled))]
    [NotifyPropertyChangedFor(nameof(ExchangeRateOpacity))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial Currency? SelectedCurrency { get; set; }

    public double ExchangeRateOpacity => IsExchangeRateEnabled ? 1.0 : 0.4;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(AccountAmountDisplay))]
    public partial decimal ExchangeRate { get; set; } = 1m;

    [ObservableProperty]
    public partial string? SaveError { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Currency> AvailableCurrencies { get; set; } = [];

    [ObservableProperty]
    public partial bool IsDetailsExpanded { get; set; }

    public bool IsExchangeRateEnabled =>
        SelectedCurrency is not null && SelectedCurrency.Code != _accountCurrencyCode;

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
    public string Title      => IsEditMode ? "Edit Transaction" : "New Transaction";

    public AddEditTransactionViewModel(
        Guid accountId,
        string accountCurrencyCode,
        Action onClose,
        ITransactionAgent transactionAgent,
        ICurrencyAgent currencyAgent,
        ICategoryAgent? categoryAgent = null,
        Transaction? editTransaction = null,
        ICounterpartyAgent? counterpartyAgent = null,
        ITagAgent? tagAgent = null)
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
        _editCurrencyCode    = editTransaction?.Currency.Code;
        _editExchangeRate    = editTransaction?.ExchangeRate;
        _editCategoryId      = editTransaction?.CategoryId;
        _editCounterpartyId  = editTransaction?.CounterpartyId;
        _editType            = editTransaction?.Type ?? TransactionType.Expense;
        _originalCreatedAt   = editTransaction?.CreatedAt ?? DateTimeOffset.UtcNow;

        var now = DateTimeOffset.Now;

        if (editTransaction is not null)
        {
            SelectedType = editTransaction.Type;
            AmountText   = editTransaction.Amount.ToString("F2", CultureInfo.InvariantCulture);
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
        if (!IsExchangeRateEnabled)
            ExchangeRate = 1m;
    }

    partial void OnSelectedTypeChanged(TransactionType value)
    {
        if (_counterpartiesLoaded)
            ApplyCounterpartyKind();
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
        var wasOpen = CategoryField.IsDropDownOpen || CounterpartyField.IsDropDownOpen || TagsField.Input.IsDropDownOpen;
        TagsField.CloseSuggestions();
        CategoryField.IsDropDownOpen     = false;
        CounterpartyField.IsDropDownOpen = false;
        return wasOpen;
    }

    [RelayCommand] private void SelectIncome()  => SelectedType = TransactionType.Income;
    [RelayCommand] private void SelectExpense() => SelectedType = TransactionType.Expense;

    [RelayCommand]
    private void SelectColor(string color) => Color = string.IsNullOrEmpty(color) ? null : color;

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
        return hc.ToHashCode();
    }

    private bool CanSave()
    {
        if (!decimal.TryParse(AmountText, NumberStyles.Any, CultureInfo.InvariantCulture, out var a) || a <= 0)
            return false;
        if (SelectedCurrency is null)
            return false;
        if (!SelectedDate.HasValue)
            return false;
        if (TimeHour < 0 || TimeHour > 23 || TimeMinute < 0 || TimeMinute > 59)
            return false;
        return IsDirty();
    }

    public static DateTimeOffset ComposeTransactionDate(DateTime date, int hour, int minute, TimeZoneInfo zone)
    {
        var local = new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        SaveError = null;

        decimal.TryParse(AmountText, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount);

        DateTimeOffset transactionDate;
        try
        {
            transactionDate = ComposeTransactionDate(SelectedDate!.Value, TimeHour, TimeMinute, TimeZoneInfo.Local);
        }
        catch
        {
            SaveError = "Invalid date or time.";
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
            Description         = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            Note                = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim(),
            Color               = Color,
            CategoryId          = category.Id,
            CounterpartyId      = counterparty.Id,
            TagIds              = _tagsLoaded ? TagsField.TagIds : _editTagIds,
            IsDebit             = SelectedType == TransactionType.Expense,
            TransactionDate     = transactionDate,
            CreatedAt           = _originalCreatedAt,
            UpdatedAt           = DateTimeOffset.UtcNow,
        };

        var result = _editId.HasValue
            ? await _transactionAgent.UpdateAsync(transaction)
            : await _transactionAgent.AddAsync(transaction);

        if (result.IsSuccess)
            _onClose();
        else
            SaveError = "Failed to save transaction. Please try again.";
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

    [RelayCommand] private void IncrementHour()   => TimeHour   = TimeHour   >= 23 ? 0  : TimeHour   + 1;
    [RelayCommand] private void DecrementHour()   => TimeHour   = TimeHour   <= 0  ? 23 : TimeHour   - 1;
    [RelayCommand] private void IncrementMinute() => TimeMinute = TimeMinute >= 59 ? 0  : TimeMinute + 1;
    [RelayCommand] private void DecrementMinute() => TimeMinute = TimeMinute <= 0  ? 59 : TimeMinute - 1;

    [RelayCommand]
    private void Cancel() => _onClose();
}
