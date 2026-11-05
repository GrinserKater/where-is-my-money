using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

public class ConfirmDeleteTransactionViewModelTests
{
    [Fact]
    public void ConfirmMessage_ContainsAmountAndDate()
    {
        var vm = new ConfirmDeleteTransactionViewModel(
            "-100.00 EUR", "01 Jan 2026",
            onConfirm: () => { }, onCancel: () => { });

        Assert.Contains("-100.00 EUR", vm.ConfirmMessage);
        Assert.Contains("01 Jan 2026", vm.ConfirmMessage);
    }

    [Fact]
    public void ConfirmCommand_InvokesOnConfirm()
    {
        var invoked = false;
        var vm = new ConfirmDeleteTransactionViewModel(
            "-100.00 EUR", "01 Jan 2026",
            onConfirm: () => invoked = true, onCancel: () => { });

        vm.ConfirmCommand.Execute(null);

        Assert.True(invoked);
    }

    [Fact]
    public void CancelCommand_InvokesOnCancel()
    {
        var invoked = false;
        var vm = new ConfirmDeleteTransactionViewModel(
            "-100.00 EUR", "01 Jan 2026",
            onConfirm: () => { }, onCancel: () => invoked = true);

        vm.CancelCommand.Execute(null);

        Assert.True(invoked);
    }
}
