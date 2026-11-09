using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class TransactionRowViewModelTests
{
    private static Transaction BuildTransaction(
        TransactionType type        = TransactionType.Income,
        bool            isDebit     = false,
        decimal         amount      = 100m,
        string?         description = null,
        bool            isEdited    = false) => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = Guid.NewGuid(),
        Type                = type,
        Amount              = amount,
        ConvertedAmount     = amount,
        Currency            = new Currency { Code = "EUR", Name = "Euro" },
        AccountCurrencyCode = "EUR",
        ExchangeRate        = 1m,
        IsDebit             = isDebit,
        IsEdited            = isEdited,
        TransactionDate     = DateTimeOffset.UtcNow,
        Description         = description,
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    [Fact]
    public void AmountDisplay_ShowsPlus_ForIncome()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(TransactionType.Income, isDebit: false, amount: 100m), "EUR");

        Assert.StartsWith("+", vm.AmountDisplay);
        Assert.Contains("100.00", vm.AmountDisplay);
        Assert.Contains("EUR", vm.AmountDisplay);
    }

    [Fact]
    public void AmountDisplay_ShowsMinus_ForExpense()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(TransactionType.Expense, isDebit: true, amount: 100m), "EUR");

        Assert.StartsWith("-", vm.AmountDisplay);
        Assert.Contains("100.00", vm.AmountDisplay);
    }

    [Fact]
    public void IsEdited_IsFalse_WhenNotEdited()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(isEdited: false), "EUR");

        Assert.False(vm.IsEdited);
    }

    [Fact]
    public void IsEdited_IsTrue_WhenEdited()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(isEdited: true), "EUR");

        Assert.True(vm.IsEdited);
    }

    [Fact]
    public void Description_IsEmpty_WhenNull()
    {
        var vm = new TransactionRowViewModel(
            BuildTransaction(TransactionType.Income, description: null), "EUR");

        Assert.Equal("", vm.Description);
    }
}
