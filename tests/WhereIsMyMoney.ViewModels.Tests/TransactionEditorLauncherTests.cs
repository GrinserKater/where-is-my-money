using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class TransactionEditorLauncherTests
{
    internal sealed class FirstScreen : ViewModelBase
    {
    }

    private static readonly Account Main = new() { Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "CHF" } };

    private sealed class Setup
    {
        public FirstScreen           First        { get; } = new();
        public ShellViewModel        Shell        { get; }
        public PagedTransactionAgent Transactions { get; } = new();
        public TransactionEditorLauncher Launcher { get; }
        public int Changes { get; private set; }

        public Setup()
        {
            Shell    = new ShellViewModel(First);
            Launcher = new TransactionEditorLauncher(Shell, Transactions, new NamesOfCategories(), new NamesOfCounterparties(), new FakeTagAgent(), new FakeCurrencyAgent());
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
}
