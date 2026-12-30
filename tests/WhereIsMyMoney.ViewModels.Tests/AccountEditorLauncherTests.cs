using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountEditorLauncherTests
{
    private sealed class Setup
    {
        public FakeAccountAgent     Accounts     { get; } = new();
        public FakeGroupAgent       Groups       { get; } = new();
        public FakeCurrencyAgent    Currencies   { get; } = new();
        public FakeTransactionAgent Transactions { get; } = new();
        public ShellViewModel       Shell        { get; }
        public ViewModelBase        First        { get; } = new FirstScreen();
        public int                  Saved        { get; set; }
        public AccountEditorLauncher Launcher    { get; }

        public Setup()
        {
            Shell    = new ShellViewModel(First);
            Launcher = new AccountEditorLauncher(Shell, Accounts, Groups, Currencies, Transactions, () => { Saved++; return Task.CompletedTask; });
        }
    }

    internal sealed class FirstScreen : ViewModelBase
    {
    }

    [Fact]
    public async Task Open_ShowsTheFormOfANewAccountOverTheList_AndLoadsIt()
    {
        var s = new Setup();

        await s.Launcher.Open(null);

        var editor = Assert.IsType<AccountEditorViewModel>(s.Shell.Current);
        Assert.False(editor.IsEditMode);
        Assert.True(editor.IsLoaded);
        Assert.Equal(2, s.Shell.Depth);
    }

    [Fact]
    public async Task Open_WithAnAccount_ShowsItsForm()
    {
        var s       = new Setup();
        var account = new Account { Id = Guid.NewGuid(), Name = "Main", Currency = new Currency { Code = "PLN" } };
        s.Accounts.Accounts = [account];

        await s.Launcher.Open(account);

        var editor = Assert.IsType<AccountEditorViewModel>(s.Shell.Current);
        Assert.True(editor.IsEditMode);
        Assert.Equal("Main", editor.Name);
    }

    [Fact]
    public async Task SavingTheForm_TakesItOffTheStack_AndReadsTheListAgain()
    {
        var s = new Setup();
        await s.Launcher.Open(null);
        var editor = (AccountEditorViewModel)s.Shell.Current;
        editor.Name = "Wallet";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Same(s.First, s.Shell.Current);
        Assert.Equal(1, s.Saved);
        Assert.Single(s.Accounts.Added);
    }

    [Fact]
    public async Task CancellingTheForm_TakesItOffTheStack_WithoutReadingTheList()
    {
        var s = new Setup();
        await s.Launcher.Open(null);

        ((AccountEditorViewModel)s.Shell.Current).CancelCommand.Execute(null);

        Assert.Same(s.First, s.Shell.Current);
        Assert.Equal(0, s.Saved);
    }

    [Fact]
    public async Task Back_LeavesTheFormWithoutSaving_AndAClosedFormCannotTakeAnotherScreenOff()
    {
        var s = new Setup();
        await s.Launcher.Open(null);
        var editor = (AccountEditorViewModel)s.Shell.Current;

        Assert.True(s.Shell.GoBack());
        editor.CancelCommand.Execute(null);   // the form was already left: nothing more is taken off

        Assert.Same(s.First, s.Shell.Current);
        Assert.Equal(1, s.Shell.Depth);
        Assert.Equal(0, s.Saved);
    }

    [Fact]
    public async Task WhenTheFormCannotLoad_ItIsStillShown_WithItsError()
    {
        var s = new Setup();
        s.Currencies.Fails = true;

        await s.Launcher.Open(null);

        var editor = Assert.IsType<AccountEditorViewModel>(s.Shell.Current);
        Assert.NotNull(editor.LoadError);
    }
}
