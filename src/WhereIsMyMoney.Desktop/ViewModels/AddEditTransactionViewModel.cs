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
    private readonly Action            _onClose;
    private readonly Guid?             _editId;
    private readonly string?           _editCurrencyCode;
    private readonly decimal?          _editExchangeRate;
    private readonly DateTimeOffset    _originalCreatedAt;
    private readonly DateTime          _defaultDate;
    private          int               _originalHash;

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
        Transaction? editTransaction = null)
    {
        _accountId           = accountId;
        _accountCurrencyCode = accountCurrencyCode;
        _transactionAgent    = transactionAgent;
        _currencyAgent       = currencyAgent;
        _onClose             = onClose;
        _editId              = editTransaction?.Id;
        _editCurrencyCode    = editTransaction?.Currency.Code;
        _editExchangeRate    = editTransaction?.ExchangeRate;
        _originalCreatedAt   = editTransaction?.CreatedAt ?? DateTimeOffset.UtcNow;

        var now = DateTimeOffset.Now;

        if (editTransaction is not null)
        {
            SelectedType = editTransaction.Type;
            AmountText   = editTransaction.Amount.ToString("F2", CultureInfo.InvariantCulture);
            Description  = editTransaction.Description;
            Note         = editTransaction.Note;
            Color        = editTransaction.Color;
            IsDetailsExpanded = Description is not null || Note is not null || Color is not null;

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
        var result = await _currencyAgent.FetchAllCurrenciesAsync();
        if (!result.IsSuccess) return;

        AvailableCurrencies = result.Value!;

        var targetCode   = _editCurrencyCode ?? _accountCurrencyCode;
        SelectedCurrency = AvailableCurrencies.FirstOrDefault(c => c.Code == targetCode)
                           ?? AvailableCurrencies.FirstOrDefault(c => c.Code == _accountCurrencyCode);

        if (_editId.HasValue && _editExchangeRate is { } rate)
            ExchangeRate = rate;

        SelectedDate = _defaultDate;

        if (IsEditMode)
            _originalHash = ComputeHash();
    }

    partial void OnSelectedCurrencyChanged(Currency? value)
    {
        if (!IsExchangeRateEnabled)
            ExchangeRate = 1m;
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

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        SaveError = null;

        decimal.TryParse(AmountText, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount);

        DateTimeOffset transactionDate;
        try
        {
            var d         = SelectedDate!.Value;
            var localDate = new DateTime(d.Year, d.Month, d.Day, TimeHour, TimeMinute, 0);
            transactionDate = new DateTimeOffset(localDate, DateTimeOffset.Now.Offset);
        }
        catch
        {
            SaveError = "Invalid date or time.";
            return;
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
