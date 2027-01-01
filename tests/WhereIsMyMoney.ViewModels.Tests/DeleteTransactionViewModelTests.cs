using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class DeleteTransactionViewModelTests
{
    private static readonly Transaction Lunch = new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = Guid.NewGuid(),
        Type                = TransactionType.Expense,
        Amount              = 12.5m,
        ConvertedAmount     = 12.5m,
        AccountCurrencyCode = "CHF",
        IsDebit             = true,
        TransactionDate     = new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero),
    };

    private sealed class Setup
    {
        public PagedTransactionAgent Transactions { get; } = new();
        public int Deleted   { get; private set; }
        public int Cancelled { get; private set; }

        public DeleteTransactionViewModel Dialog() => new(Transactions, Lunch, "CHF", () => Deleted++, () => Cancelled++);
    }

    [Fact]
    public void TheQuestion_SaysTheAmountAndTheDayOfTheRow()
    {
        var row = new TransactionListItem(Lunch, "CHF");

        var dialog = new Setup().Dialog();

        Assert.Equal("Delete Transaction", dialog.Title);
        Assert.Equal($"Delete transaction: {row.AmountDisplay} from {row.DateDisplay}?", dialog.Message);
        Assert.StartsWith("Delete transaction: -12", dialog.Message);
        Assert.Contains("CHF", dialog.Message);
    }

    [Fact]
    public async Task Confirming_DeletesTheTransaction_AndSaysSo()
    {
        var setup  = new Setup();
        var dialog = setup.Dialog();

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(Lunch, Assert.Single(setup.Transactions.Deleted));
        Assert.Equal(1, setup.Deleted);
        Assert.Equal(0, setup.Cancelled);
        Assert.Null(dialog.Error);
        Assert.False(dialog.IsDeleting);
    }

    [Fact]
    public void Canceling_DeletesNothing()
    {
        var setup  = new Setup();
        var dialog = setup.Dialog();

        dialog.CancelCommand.Execute(null);

        Assert.Empty(setup.Transactions.Deleted);
        Assert.Equal(1, setup.Cancelled);
        Assert.Equal(0, setup.Deleted);
    }

    [Fact]
    public async Task WhenTheTransactionCannotBeDeleted_TheQuestionSaysSo_AndStays_AndCanBeConfirmedAgain()
    {
        var setup  = new Setup();
        var dialog = setup.Dialog();
        setup.Transactions.FailsToSave = true;

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("Failed to delete transaction. Please try again.", dialog.Error);
        Assert.True(dialog.HasError);
        Assert.Equal(0, setup.Deleted);
        Assert.False(dialog.IsDeleting);
        Assert.True(dialog.ConfirmCommand.CanExecute(null));

        setup.Transactions.FailsToSave = false;
        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Null(dialog.Error);
        Assert.Equal(1, setup.Deleted);
    }

    [Fact]
    public async Task WhileTheTransactionIsDeleted_ItCannotBeConfirmedAgain()
    {
        var setup  = new Setup();
        var dialog = setup.Dialog();
        setup.Transactions.SaveGate = new TaskCompletionSource();

        var running = dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.True(dialog.IsDeleting);
        Assert.False(dialog.ConfirmCommand.CanExecute(null));

        setup.Transactions.SaveGate.SetResult();
        await running;

        Assert.Single(setup.Transactions.Deleted);
        Assert.Equal(1, setup.Deleted);
    }

    [Fact]
    public void TheQuestionOfATransfer_SaysThatTheOtherLegIsDeletedToo_AndNamesItsAccount()
    {
        var row = new TransactionListItem(Lunch, "CHF");

        var dialog = new DeleteTransactionViewModel(new PagedTransactionAgent(), Lunch, "CHF", () => { }, () => { }, isTransfer: true, otherAccountName: "Savings");

        Assert.Equal("Delete Transfer", dialog.Title);
        Assert.Equal($"Delete transfer: {row.AmountDisplay} from {row.DateDisplay}? The other leg on Savings will be deleted too.", dialog.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void WithoutTheNameOfTheOtherAccount_TheQuestionOfATransferStillSaysSo(string? name)
    {
        var row = new TransactionListItem(Lunch, "CHF");

        var dialog = new DeleteTransactionViewModel(new PagedTransactionAgent(), Lunch, "CHF", () => { }, () => { }, isTransfer: true, otherAccountName: name);

        Assert.Equal($"Delete transfer: {row.AmountDisplay} from {row.DateDisplay}? The other leg of the transfer will be deleted too.", dialog.Message);
    }

    [Fact]
    public async Task WhenATransferCannotBeDeleted_TheQuestionSaysSo()
    {
        var agent  = new PagedTransactionAgent { FailsToSave = true };
        var dialog = new DeleteTransactionViewModel(agent, Lunch, "CHF", () => { }, () => { }, isTransfer: true, otherAccountName: "Savings");

        await dialog.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal("Failed to delete transfer. Please try again.", dialog.Error);
    }
}
