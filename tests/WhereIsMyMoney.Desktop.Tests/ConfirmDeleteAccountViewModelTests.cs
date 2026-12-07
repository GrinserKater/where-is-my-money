using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The question before an account is deleted: what it says, and what its buttons do.</summary>
public class ConfirmDeleteAccountViewModelTests
{
    private static AccountLegCount Legs(string name, int legs) => new(Guid.CreateVersion7(), name, legs);

    private static ConfirmDeleteAccountViewModel Window(string name, int transactions, params AccountLegCount[] others) =>
        new(name, new AccountDeletionInfo(transactions, others), onConfirm: () => Task.CompletedTask, onCancel: () => { });

    [Fact]
    public void TheTitle_SaysWhatIsDeleted()
    {
        Assert.Equal("Delete Account", Window("Cash", 0).Title);
    }

    // ── The question ────────────────────────────────────────────────────────────────────

    [Fact]
    public void AnAccountWithoutTransactions_SaysSo()
    {
        var vm = Window("Cash", 0);

        Assert.Equal("Delete the account \"Cash\"? It has no transactions. This cannot be undone.", vm.Message);
        Assert.Null(vm.TransfersMessage);
        Assert.False(vm.HasTransfersMessage);
    }

    [Theory]
    [InlineData(1, "Delete the account \"Cash\" and its 1 transaction? This cannot be undone.")]
    [InlineData(2, "Delete the account \"Cash\" and its 2 transactions? This cannot be undone.")]
    [InlineData(12, "Delete the account \"Cash\" and its 12 transactions? This cannot be undone.")]
    public void AnAccountWithTransactions_SaysHowMany(int count, string expected)
    {
        var vm = Window("Cash", count);

        Assert.Equal(expected, vm.Message);
        Assert.False(vm.HasTransfersMessage);
    }

    // ── The transfers ───────────────────────────────────────────────────────────────────

    [Fact]
    public void OneTransfer_SaysThatItsOtherLegIsDeletedToo()
    {
        var vm = Window("Cash", 5, Legs("Savings", 1));

        Assert.True(vm.HasTransfersMessage);
        Assert.Equal(
            "1 of them is a transfer: its other leg in the account Savings (1) is deleted too, and the balance of that account changes.",
            vm.TransfersMessage);
    }

    [Fact]
    public void SeveralTransfersToOneAccount_SayTheirOtherLegsAreDeletedToo()
    {
        var vm = Window("Cash", 5, Legs("Savings", 3));

        Assert.Equal(
            "3 of them are transfers: their other legs in the account Savings (3) are deleted too, and the balance of that account changes.",
            vm.TransfersMessage);
    }

    [Fact]
    public void TransfersToTwoAccounts_NameBothWithTheirNumbers()
    {
        var vm = Window("Cash", 9, Legs("Savings", 2), Legs("Rent", 1));

        Assert.Equal(
            "3 of them are transfers: their other legs in the accounts Savings (2) and Rent (1) are deleted too, and the balances of those accounts change.",
            vm.TransfersMessage);
    }

    [Fact]
    public void TransfersToThreeAccounts_AreSeparatedByCommas_AndTheLastWithAnAnd()
    {
        var vm = Window("Cash", 9, Legs("A", 2), Legs("B", 1), Legs("C", 1));

        Assert.Equal(
            "4 of them are transfers: their other legs in the accounts A (2), B (1) and C (1) are deleted too, and the balances of those accounts change.",
            vm.TransfersMessage);
    }

    [Fact]
    public void TheNameOfTheAccount_IsQuoted_AsItIs()
    {
        var vm = Window("Rent \"2026\"", 1);

        Assert.StartsWith("Delete the account \"Rent \"2026\"\"", vm.Message);
    }

    // ── The buttons ─────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Delete_AsksForTheDeletion_AndWaitsForIt()
    {
        var finished = false;
        var vm = new ConfirmDeleteAccountViewModel(
            "Cash", new AccountDeletionInfo(0, []),
            onConfirm: async () => { await Task.Delay(20); finished = true; },
            onCancel: () => { });

        await vm.ConfirmCommand.ExecuteAsync(null);

        Assert.True(finished);
    }

    [Fact]
    public void Cancel_GoesBack_WithoutDeleting()
    {
        var confirmed = 0;
        var cancelled = 0;
        var vm = new ConfirmDeleteAccountViewModel(
            "Cash", new AccountDeletionInfo(0, []),
            onConfirm: () => { confirmed++; return Task.CompletedTask; },
            onCancel: () => cancelled++);

        vm.CancelCommand.Execute(null);

        Assert.Equal((0, 1), (confirmed, cancelled));
    }
}
