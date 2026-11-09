using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests;

public class AddEditTransactionViewModelTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction BuildTransaction() => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = Guid.NewGuid(),
        Type                = TransactionType.Expense,
        Amount              = 100m,
        ConvertedAmount     = 100m,
        Currency            = Eur,
        AccountCurrencyCode = "EUR",
        ExchangeRate        = 1m,
        IsDebit             = true,
        TransactionDate     = new DateTimeOffset(2026, 11, 1, 10, 30, 0, TimeSpan.Zero),
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    private static AddEditTransactionViewModel CreateEditVm(Transaction tx) =>
        new(tx.AccountId, "EUR", () => { }, null!, new FakeCurrencyAgent([Eur]), editTransaction: tx);

    private static AddEditTransactionViewModel CreateNewVm() =>
        new(Guid.NewGuid(), "EUR", () => { }, null!, new FakeCurrencyAgent([Eur]));

    [Fact]
    public async Task Save_IsDisabled_InEditMode_WhenNothingChanged()
    {
        var vm = CreateEditVm(BuildTransaction());
        await vm.LoadAsync();

        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_IsEnabled_InEditMode_AfterChangingField()
    {
        var vm = CreateEditVm(BuildTransaction());
        await vm.LoadAsync();

        vm.SelectedType = TransactionType.Income;

        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_IsDisabled_InEditMode_AfterRevertingAllChanges()
    {
        var vm = CreateEditVm(BuildTransaction());
        await vm.LoadAsync();

        vm.SelectedType = TransactionType.Income;
        Assert.True(vm.SaveCommand.CanExecute(null));

        vm.SelectedType = TransactionType.Expense;
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task Save_IsEnabled_ForNewTransaction_WhenFormValid()
    {
        var vm = CreateNewVm();
        await vm.LoadAsync();

        vm.AmountText = "50.00";

        Assert.True(vm.SaveCommand.CanExecute(null));
    }

    private sealed class FakeCurrencyAgent(IReadOnlyList<Currency> currencies) : ICurrencyAgent
    {
        public Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync() =>
            Task.FromResult(Result<IReadOnlyList<Currency>>.Success(currencies));
    }
}
