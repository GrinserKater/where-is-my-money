using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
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
    private readonly Action            _onClose;
    private readonly Guid?             _editId;
    private readonly string?           _editCurrencyCode;
    private readonly decimal?          _editExchangeRate;
    private readonly Guid?             _editCategoryId;
    private readonly DateTimeOffset    _originalCreatedAt;
    private readonly DateTime          _defaultDate;
    private          int               _originalHash;
    private          List<CategoryPickerItem> _allCategories     = [];
    private          HashSet<string>         _archivedRootNames = new(StringComparer.OrdinalIgnoreCase);
    private          bool                    _filteringInProgress;

    public bool IsCategoryDropDownOpen  { get; set; }
    public bool IsNavigatingByKeyboard  { get; set; }

    public event EventHandler? DropDownCloseRequested;
    internal void RequestDropDownClose() => DropDownCloseRequested?.Invoke(this, EventArgs.Empty);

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
    public partial TransactionType SelectedType { get; set; } = TransactionType.Expense;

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
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(HasCategoryInput))]
    [NotifyPropertyChangedFor(nameof(IsSelectedCategoryArchived))]
    public partial CategoryPickerItem? SelectedCategory { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyPropertyChangedFor(nameof(HasCategoryInput))]
    public partial string CategoryText { get; set; } = string.Empty;

    public bool HasCategoryInput => SelectedCategory is not null || !string.IsNullOrWhiteSpace(CategoryText);

    public bool IsSelectedCategoryArchived => SelectedCategory?.IsArchived == true;

    public ObservableCollection<CategoryPickerItem> AvailableCategories { get; } = [];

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
        Transaction? editTransaction = null)
    {
        _accountId           = accountId;
        _accountCurrencyCode = accountCurrencyCode;
        _transactionAgent    = transactionAgent;
        _currencyAgent       = currencyAgent;
        _categoryAgent       = categoryAgent;
        _onClose             = onClose;
        _editId              = editTransaction?.Id;
        _editCurrencyCode    = editTransaction?.Currency.Code;
        _editExchangeRate    = editTransaction?.ExchangeRate;
        _editCategoryId      = editTransaction?.CategoryId;
        _originalCreatedAt   = editTransaction?.CreatedAt ?? DateTimeOffset.UtcNow;

        var now = DateTimeOffset.Now;

        if (editTransaction is not null)
        {
            SelectedType = editTransaction.Type;
            AmountText   = editTransaction.Amount.ToString("F2", CultureInfo.InvariantCulture);
            Description  = editTransaction.Description;
            Note         = editTransaction.Note;
            Color        = editTransaction.Color;
            IsDetailsExpanded = Description is not null || Note is not null || Color is not null || _editCategoryId.HasValue;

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
                _archivedRootNames = all
                    .Where(c => c.IsArchived && c.ParentId is null)
                    .Select(c => c.Name)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                _allCategories = all
                    .Where(c => !c.IsArchived || c.Id == _editCategoryId)
                    .Select(c => new CategoryPickerItem(
                        c.Id,
                        c.Name,
                        c.ParentId.HasValue && parentDict.TryGetValue(c.ParentId.Value, out var pn) ? pn : null,
                        c.IsArchived))
                    .OrderBy(c => c.ParentName ?? c.Name)
                    .ThenBy(c => c.Name)
                    .ToList();
                AvailableCategories.Clear();
                foreach (var item in _allCategories)
                    AvailableCategories.Add(item);
                if (_editCategoryId.HasValue)
                    SelectedCategory = _allCategories.FirstOrDefault(c => c.Id == _editCategoryId.Value);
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

    partial void OnCategoryTextChanged(string value)
    {
        if (IsNavigatingByKeyboard) return;
        if (SelectedCategory is not null && string.Equals(value, SelectedCategory.Name, StringComparison.Ordinal))
            return;
        Dispatcher.UIThread.Post(() =>
        {
            FilterCategories(CategoryText);
            if (AvailableCategories.Count == 0)
                RequestDropDownClose();
        });
    }

    public bool HasCategoryMatches(string text)
        => string.IsNullOrWhiteSpace(text)
            ? _allCategories.Count > 0
            : _allCategories.Any(c => c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                                   || (c.ParentName?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false));

    public void FilterCategories(string text)
    {
        if (_filteringInProgress) return;
        _filteringInProgress = true;
        try
        {
            IReadOnlyList<CategoryPickerItem> target = string.IsNullOrWhiteSpace(text)
                ? _allCategories
                : _allCategories
                    .Where(c => c.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                             || (c.ParentName?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false))
                    .ToList();

            for (var i = AvailableCategories.Count - 1; i >= 0; i--)
            {
                if (!target.Contains(AvailableCategories[i]))
                    AvailableCategories.RemoveAt(i);
            }

            for (var i = 0; i < target.Count; i++)
            {
                var item    = target[i];
                var current = AvailableCategories.IndexOf(item);
                if (current < 0)
                    AvailableCategories.Insert(i, item);
                else if (current != i)
                    AvailableCategories.Move(current, i);
            }
        }
        finally
        {
            _filteringInProgress = false;
        }
    }

    [RelayCommand] private void SelectIncome()  => SelectedType = TransactionType.Income;
    [RelayCommand] private void SelectExpense() => SelectedType = TransactionType.Expense;

    [RelayCommand]
    private void SelectColor(string color) => Color = string.IsNullOrEmpty(color) ? null : color;

    [RelayCommand]
    private void ToggleDetails() => IsDetailsExpanded = !IsDetailsExpanded;

    [RelayCommand]
    private void ClearCategory()
    {
        SelectedCategory = null;
        CategoryText     = string.Empty;
    }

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
        var categoryKey = SelectedCategory?.Id.ToString()
                          ?? (string.IsNullOrWhiteSpace(CategoryText) ? null : CategoryText.Trim().ToLowerInvariant());
        hc.Add(categoryKey);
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

        Guid? resolvedCategoryId = SelectedCategory?.Id;
        if (resolvedCategoryId is null && !string.IsNullOrWhiteSpace(CategoryText) && _categoryAgent is not null)
        {
            var trimmed  = CategoryText.Trim();
            var existing = _allCategories.FirstOrDefault(c =>
                string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
                resolvedCategoryId = existing.Id;
            else
            {
                if (_archivedRootNames.Contains(trimmed))
                {
                    SaveError = $"A category named \"{trimmed}\" is archived. Restore it in Categories first.";
                    return;
                }
                var newCategory = new Category { Id = Guid.CreateVersion7(), Name = trimmed, ParentId = null };
                var catResult   = await _categoryAgent.AddAsync(newCategory);
                if (catResult.IsSuccess)
                    resolvedCategoryId = newCategory.Id;
                else
                {
                    SaveError = "Failed to create category.";
                    return;
                }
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
            CategoryId          = resolvedCategoryId,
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

    [RelayCommand] private void IncrementHour()   => TimeHour   = TimeHour   >= 23 ? 0  : TimeHour   + 1;
    [RelayCommand] private void DecrementHour()   => TimeHour   = TimeHour   <= 0  ? 23 : TimeHour   - 1;
    [RelayCommand] private void IncrementMinute() => TimeMinute = TimeMinute >= 59 ? 0  : TimeMinute + 1;
    [RelayCommand] private void DecrementMinute() => TimeMinute = TimeMinute <= 0  ? 59 : TimeMinute - 1;

    [RelayCommand]
    private void Cancel() => _onClose();
}
