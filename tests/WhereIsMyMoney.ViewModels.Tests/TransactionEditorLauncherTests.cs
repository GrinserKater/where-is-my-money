using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class TransactionEditorLauncherTests
{
    internal sealed class FirstScreen : ViewModelBase
    {
    }

    private static readonly Account Main = new() { Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "CHF" } };
    private static readonly Account Other = new() { Id = Guid.NewGuid(), Name = "Savings", Currency = new Currency { Code = "EUR" } };
    private static readonly Account Old   = new() { Id = Guid.NewGuid(), Name = "Old", Currency = new Currency { Code = "CHF" } };

    private sealed class Setup
    {
        public FirstScreen           First        { get; } = new();
        public ShellViewModel        Shell        { get; }
        public PagedTransactionAgent Transactions { get; } = new();
        public TransactionEditorLauncher Launcher { get; }
        public int Changes { get; private set; }
        public List<AccountListItem> Accounts { get; } = [new AccountListItem(Main), new AccountListItem(Other), new AccountListItem(Old with { IsArchived = true })];

        public Setup()
        {
            Shell    = new ShellViewModel(First);
            Launcher = new TransactionEditorLauncher(Shell, Transactions, new NamesOfCategories(), new NamesOfCounterparties(), new FakeTagAgent(), new FakeCurrencyAgent(), () => Accounts);
        }

        public Task Open(Transaction? transaction = null) =>
            Launcher.Open(new AccountListItem(Main, 10m), transaction, () =>
            {
                Changes++;
                return Task.CompletedTask;
            });
    }

    private static Transaction Expense() => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = Main.Id,
        Type                = TransactionType.Expense,
        Amount              = 20m,
        ConvertedAmount     = 20m,
        Currency            = new Currency { Code = "CHF" },
        AccountCurrencyCode = "CHF",
        IsDebit             = true,
        TransactionDate     = new DateTimeOffset(2026, 3, 15, 10, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public async Task Open_ShowsTheFormOverTheScreen_AndLoadsIt()
    {
        var setup = new Setup();

        await setup.Open();

        var editor = Assert.IsType<TransactionEditorViewModel>(setup.Shell.Current);
        Assert.True(editor.IsLoaded);
        Assert.False(editor.IsEditMode);
        Assert.Equal("CHF", editor.CurrencyCode);
        Assert.Equal(2, setup.Shell.Depth);
    }

    [Fact]
    public async Task Open_WithATransaction_ShowsItsForm()
    {
        var setup = new Setup();

        await setup.Open(Expense());

        Assert.True(Assert.IsType<TransactionEditorViewModel>(setup.Shell.Current).IsEditMode);
    }

    [Fact]
    public async Task ASavedTransaction_ClosesTheForm_AndSaysThatSomethingChanged()
    {
        var setup = new Setup();
        await setup.Open();
        var editor = (TransactionEditorViewModel)setup.Shell.Current;
        editor.AmountText = "5";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Same(setup.First, setup.Shell.Current);
        Assert.Equal(1, setup.Changes);
        Assert.Equal(Main.Id, Assert.Single(setup.Transactions.Added).AccountId);
    }

    [Fact]
    public async Task ACanceledForm_IsOnlyClosed()
    {
        var setup = new Setup();
        await setup.Open();
        var editor = (TransactionEditorViewModel)setup.Shell.Current;

        editor.CancelCommand.Execute(null);

        Assert.Same(setup.First, setup.Shell.Current);
        Assert.Equal(0, setup.Changes);
        Assert.Empty(setup.Transactions.Added);
    }

    [Fact]
    public async Task ADeletedTransaction_ClosesTheForm_AndSaysThatSomethingChanged()
    {
        var setup = new Setup();
        var edited = Expense();
        await setup.Open(edited);
        var editor = (TransactionEditorViewModel)setup.Shell.Current;
        editor.DeleteCommand.Execute(null);

        await editor.DeleteDialog!.ConfirmCommand.ExecuteAsync(null);

        Assert.Same(setup.First, setup.Shell.Current);
        Assert.Equal(1, setup.Changes);
        Assert.Equal(edited.Id, Assert.Single(setup.Transactions.Deleted).Id);
    }

    [Fact]
    public async Task AFormThatWasAlreadyClosed_DoesNotCloseAnotherScreen()
    {
        var setup = new Setup();
        await setup.Open();
        var editor = (TransactionEditorViewModel)setup.Shell.Current;
        var above  = new FirstScreen();
        setup.Shell.Push(above);

        editor.CancelCommand.Execute(null);

        Assert.Same(above, setup.Shell.Current);
        Assert.Equal(3, setup.Shell.Depth);
    }

    [Fact]
    public async Task TheFormOffersTheAccountsOfTheApp_ForATransfer_WithoutTheArchivedOnes()
    {
        var setup = new Setup();

        await setup.Open();

        var editor = (TransactionEditorViewModel)setup.Shell.Current;
        Assert.Equal(["Main", "Savings"], editor.AvailableAccounts.Select(a => a.Name));
        Assert.Equal(["Savings"], editor.TargetAccounts.Select(a => a.Name));
        Assert.Equal("EUR", setup.Accounts[1].CurrencyCode);
        Assert.Equal("EUR", editor.AvailableAccounts[1].CurrencyCode);
        Assert.Equal(Main.Id, editor.SourceAccount!.Id);
    }

    [Fact]
    public async Task ATransferIsOpenedWithItsOtherLeg_AndSavedAsATransfer()
    {
        var setup = new Setup();
        var debit  = Transfer(Main, isDebit: true, 20m);
        var credit = Transfer(Other, isDebit: false, 19m);
        var linkedDebit  = debit with { LinkedTransactionId = credit.Id };
        var linkedCredit = credit with { LinkedTransactionId = debit.Id };

        await setup.Launcher.Open(new AccountListItem(Main), linkedDebit, () => Task.CompletedTask, linkedCredit);

        var editor = (TransactionEditorViewModel)setup.Shell.Current;
        Assert.True(editor.IsTransfer);
        Assert.Equal("Edit Transfer", editor.Title);
        Assert.Equal(Other.Id, editor.TargetAccount!.Id);
    }

    private static Transaction Transfer(Account account, bool isDebit, decimal amount) => new()
    {
        Id                  = Guid.NewGuid(),
        AccountId           = account.Id,
        Type                = TransactionType.Transfer,
        Amount              = amount,
        ConvertedAmount     = amount,
        Currency            = account.Currency,
        AccountCurrencyCode = account.Currency.Code,
        ExchangeRate        = 1m,
        IsDebit             = isDebit,
        TransactionDate     = new DateTimeOffset(2026, 3, 15, 10, 0, 0, TimeSpan.Zero),
    };
}
