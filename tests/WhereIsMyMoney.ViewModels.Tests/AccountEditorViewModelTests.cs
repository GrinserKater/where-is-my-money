using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountEditorViewModelTests
{
    private sealed class Setup
    {
        public FakeAccountAgent     Accounts     { get; } = new();
        public FakeGroupAgent       Groups       { get; } = new();
        public FakeCurrencyAgent    Currencies   { get; } = new();
        public FakeTransactionAgent Transactions { get; } = new();
        public int Saved     { get; set; }
        public int Cancelled { get; set; }

        public AccountEditorViewModel Editor(Account? edit = null) =>
            new(Accounts, Groups, Currencies, Transactions, () => Saved++, () => Cancelled++, edit);

        public async Task<AccountEditorViewModel> LoadedAsync(Account? edit = null)
        {
            var editor = Editor(edit);
            await editor.LoadCommand.ExecuteAsync(null);
            return editor;
        }
    }

    private static Account Existing(decimal initial = 100m, AccountGroup? group = null) => new()
    {
        Id             = Guid.NewGuid(),
        Name           = "Main",
        Currency       = new Currency { Code = "PLN", Name = "Polish złoty" },
        InitialBalance = initial,
        Group          = group,
        Icon           = "card",
        Color          = "#7C6AF7",
        IsHidden       = true,
        IsArchived     = true,
        SortOrder      = 7,
        ExternalSource = "dc",
        ExternalId     = "42",
    };

    // ── Loading ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Load_OffersTheCurrenciesAndTheGroups_AndTheNewFormIsEmpty()
    {
        var s = new Setup();
        s.Groups.Groups = [new AccountGroup { Id = Guid.NewGuid(), Name = "Cash" }];

        var editor = await s.LoadedAsync();

        Assert.True(editor.IsLoaded);
        Assert.Equal(["PLN", "EUR"], editor.AvailableCurrencies.Select(c => c.Code).ToArray());
        Assert.Equal(["Cash"], editor.AvailableGroups.Select(g => g.Name).ToArray());
        Assert.False(editor.IsEditMode);
        Assert.Equal("New Account", editor.Title);
        Assert.Equal(string.Empty, editor.Name);
        Assert.Null(editor.SelectedCurrency);
        Assert.Equal(string.Empty, editor.BalanceText);
        Assert.Null(editor.BalanceError);
    }

    [Fact]
    public async Task Load_WhenTheCurrenciesOrTheGroupsCannotBeRead_SaysSo_AndTheFormCannotBeSaved()
    {
        var s = new Setup();
        s.Currencies.Fails = true;
        var editor = s.Editor();
        editor.Name = "Main";

        await editor.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Failed to read the data. Please try again.", editor.LoadError);
        Assert.False(editor.IsLoaded);
        Assert.False(editor.SaveCommand.CanExecute(null));

        s.Currencies.Fails   = false;
        s.Groups.FailsToFetch = true;
        await editor.LoadCommand.ExecuteAsync(null);
        Assert.NotNull(editor.LoadError);

        s.Groups.FailsToFetch = false;
        await editor.LoadCommand.ExecuteAsync(null);
        Assert.Null(editor.LoadError);
        Assert.True(editor.IsLoaded);
    }

    [Fact]
    public async Task EditingAnAccount_ShowsItsValues_AndItsCurrentBalance()
    {
        var s       = new Setup();
        var group   = new AccountGroup { Id = Guid.NewGuid(), Name = "Cash" };
        var account = Existing(initial: 100m, group);
        s.Groups.Groups = [group];
        s.Transactions.Sums[account.Id] = -30.5m;

        var editor = await s.LoadedAsync(account);

        Assert.True(editor.IsEditMode);
        Assert.Equal("Edit Account", editor.Title);
        Assert.Equal("Main", editor.Name);
        Assert.Equal("PLN", editor.SelectedCurrency!.Code);
        Assert.Equal("69.50", editor.BalanceText);
        Assert.Equal("Cash", editor.GroupNameInput);
        Assert.True(editor.IsHidden);
        Assert.Equal("card", editor.Icon);
        Assert.Equal("#7C6AF7", editor.Color);
    }

    [Fact]
    public async Task EditingAnAccount_WhenTheBalanceCannotBeRead_SaysSo()
    {
        var s = new Setup();
        s.Transactions.FailsToSum = true;

        var editor = await s.LoadedAsync(Existing());

        Assert.NotNull(editor.LoadError);
        Assert.False(editor.IsLoaded);
    }

    // ── What is needed to save ──────────────────────────────────────────────────────────

    [Fact]
    public async Task TheNameAndTheCurrencyAreNeeded_ToSave()
    {
        var s      = new Setup();
        var editor = await s.LoadedAsync();
        Assert.False(editor.SaveCommand.CanExecute(null));

        editor.Name = "   ";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];
        Assert.False(editor.SaveCommand.CanExecute(null));

        editor.Name = "Main";
        Assert.True(editor.SaveCommand.CanExecute(null));

        editor.SelectedCurrency = null;
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public void BeforeTheFormIsLoaded_ItCannotBeSaved_AndSaysNothingAboutTheBalance()
    {
        var s      = new Setup();
        var editor = s.Editor(Existing());

        Assert.False(editor.SaveCommand.CanExecute(null));
        Assert.Null(editor.BalanceError);
    }

    // ── A new account ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SavingANewAccount_AddsItWithWhatWasEntered_AndClosesTheForm()
    {
        var s      = new Setup();
        var editor = await s.LoadedAsync();
        editor.Name             = "  Wallet ";
        editor.SelectedCurrency = editor.AvailableCurrencies[1];
        editor.BalanceText      = "250.75";
        editor.IsHidden         = true;
        editor.SelectIconCommand.Execute("house");
        editor.Color            = "#112233";

        await editor.SaveCommand.ExecuteAsync(null);

        var account = Assert.Single(s.Accounts.Added);
        Assert.NotEqual(Guid.Empty, account.Id);
        Assert.Equal("Wallet", account.Name);
        Assert.Equal("EUR", account.Currency.Code);
        Assert.Equal(250.75m, account.InitialBalance);
        Assert.True(account.IsHidden);
        Assert.Equal("house", account.Icon);
        Assert.Equal("#112233", account.Color);
        Assert.Null(account.Group);
        Assert.Equal(1, s.Saved);
        Assert.Empty(s.Accounts.Updated);
        Assert.Empty(s.Transactions.Added);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("12", 12)]
    [InlineData("12.5", 12.5)]
    [InlineData("12,5", 12.5)]
    [InlineData("-3,25", -3.25)]
    [InlineData("1 000,50", 1000.50)]
    [InlineData("1,000.50", 1000.50)]
    [InlineData("1.000,50", 1000.50)]
    public async Task TheBalanceIsReadWithACommaOrADot(string text, double expected)
    {
        var s      = new Setup();
        var editor = await s.LoadedAsync();
        editor.Name = "Main";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];
        editor.BalanceText = text;

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal((decimal)expected, Assert.Single(s.Accounts.Added).InitialBalance);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.2.3")]
    [InlineData("12-")]
    [InlineData("1e5")]
    public async Task ABalanceThatIsNotANumber_SaysSo_AndCannotBeSaved(string text)
    {
        var s      = new Setup();
        var editor = await s.LoadedAsync();
        editor.Name = "Main";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];

        editor.BalanceText = text;

        Assert.Equal("Enter a valid amount.", editor.BalanceError);
        Assert.False(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task ANameThatIsTooLong_IsCut_AndTheFieldSaysSo()
    {
        var s      = new Setup();
        var editor = await s.LoadedAsync();
        editor.SelectedCurrency = editor.AvailableCurrencies[0];

        editor.Name = new string('a', Account.MaxNameLength);
        Assert.Equal($"Max {Account.MaxNameLength} chars. Longer text will be cut.", editor.NameMessage);
        editor.Name = new string('a', Account.MaxNameLength + 5);
        Assert.Equal($"Max {Account.MaxNameLength} chars (now {Account.MaxNameLength + 5}). Longer text will be cut.", editor.NameMessage);

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(Account.MaxNameLength, Assert.Single(s.Accounts.Added).Name.Length);
    }

    // ── The group ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AGroupThatExists_IsUsed_AndNoNewOneIsMade_EvenWhenTheCaseDiffers()
    {
        var s     = new Setup();
        var cash  = new AccountGroup { Id = Guid.NewGuid(), Name = "Cash" };
        s.Groups.Groups = [cash];
        var editor = await s.LoadedAsync();
        editor.Name = "Main";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];

        editor.GroupNameInput = "  cash ";
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(cash.Id, Assert.Single(s.Accounts.Added).Group!.Id);
        Assert.Empty(s.Groups.Added);
    }

    [Fact]
    public async Task ChoosingAGroup_PutsItsNameInTheField()
    {
        var s    = new Setup();
        var cash = new AccountGroup { Id = Guid.NewGuid(), Name = "Cash" };
        s.Groups.Groups = [cash];
        var editor = await s.LoadedAsync();

        editor.SelectGroupCommand.Execute(cash);
        Assert.Equal("Cash", editor.GroupNameInput);

        editor.SelectGroupCommand.Execute(null);
        Assert.Equal(string.Empty, editor.GroupNameInput);
    }

    [Fact]
    public async Task ANameThatNoGroupHas_MakesANewGroup_WhenTheAccountIsSaved()
    {
        var s      = new Setup();
        var editor = await s.LoadedAsync();
        editor.Name = "Main";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];
        editor.GroupNameInput = "  Travel ";

        await editor.SaveCommand.ExecuteAsync(null);

        var group = Assert.Single(s.Groups.Added);
        Assert.Equal("Travel", group.Name);
        Assert.Equal(group.Id, Assert.Single(s.Accounts.Added).Group!.Id);
    }

    [Fact]
    public async Task WhenTheNewGroupCannotBeMade_TheAccountIsNotSaved_AndTheErrorIsSaid()
    {
        var s = new Setup();
        s.Groups.FailsToAdd = true;
        var editor = await s.LoadedAsync();
        editor.Name = "Main";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];
        editor.GroupNameInput = "Travel";

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Failed to create group. Please try again.", editor.SaveError);
        Assert.Empty(s.Accounts.Added);
        Assert.Equal(0, s.Saved);
        Assert.False(editor.IsSaving);
    }

    [Fact]
    public async Task AnEmptyGroupField_MeansNoGroup_EvenForAnAccountThatHadOne()
    {
        var s     = new Setup();
        var group = new AccountGroup { Id = Guid.NewGuid(), Name = "Cash" };
        s.Groups.Groups = [group];
        var account = Existing(group: group);
        s.Accounts.Accounts = [account];
        var editor = await s.LoadedAsync(account);

        editor.GroupNameInput = "";
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Null(Assert.Single(s.Accounts.Updated).Group);
    }

    // ── Editing ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SavingAnEditedAccount_UpdatesIt_AndKeepsWhatTheFormDoesNotShow()
    {
        var s       = new Setup();
        var account = Existing();
        s.Accounts.Accounts = [account];
        var editor = await s.LoadedAsync(account);

        editor.Name = "Renamed";
        await editor.SaveCommand.ExecuteAsync(null);

        var saved = Assert.Single(s.Accounts.Updated);
        Assert.Equal(account.Id, saved.Id);
        Assert.Equal("Renamed", saved.Name);
        Assert.Equal(account.SortOrder, saved.SortOrder);
        Assert.Equal(account.IsArchived, saved.IsArchived);
        Assert.Equal(account.ExternalSource, saved.ExternalSource);
        Assert.Equal(account.ExternalId, saved.ExternalId);
        Assert.Equal(100m, saved.InitialBalance);
        Assert.Empty(s.Accounts.Added);
        Assert.Empty(s.Transactions.Added);
        Assert.Equal(1, s.Saved);
    }

    [Theory]
    [InlineData("120.00", 20, false)]
    [InlineData("75,25", 24.75, true)]
    public async Task ChangingTheBalanceOfAnAccount_AddsABalanceAdjustmentForTheDifference(string text, double amount, bool isDebit)
    {
        var s       = new Setup();
        var account = Existing(initial: 100m);
        s.Accounts.Accounts = [account];
        var editor = await s.LoadedAsync(account);

        editor.BalanceText = text;
        await editor.SaveCommand.ExecuteAsync(null);

        var adjustment = Assert.Single(s.Transactions.Added);
        Assert.Equal(TransactionType.BalanceAdjustment, adjustment.Type);
        Assert.Equal(account.Id, adjustment.AccountId);
        Assert.Equal((decimal)amount, adjustment.Amount);
        Assert.Equal((decimal)amount, adjustment.ConvertedAmount);
        Assert.Equal(isDebit, adjustment.IsDebit);
        Assert.Equal("PLN", adjustment.AccountCurrencyCode);
        Assert.Equal(100m, Assert.Single(s.Accounts.Updated).InitialBalance);   // the opening balance stays; the adjustment makes the difference
    }

    [Fact]
    public async Task TheDifferenceIsFromTheCurrentBalance_NotFromTheOpeningOne()
    {
        var s       = new Setup();
        var account = Existing(initial: 100m);
        s.Accounts.Accounts = [account];
        s.Transactions.Sums[account.Id] = 50m;   // the current balance is 150
        var editor = await s.LoadedAsync(account);
        Assert.Equal("150.00", editor.BalanceText);

        editor.BalanceText = "160";
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal(10m, Assert.Single(s.Transactions.Added).Amount);
    }

    [Fact]
    public async Task AnEmptyBalanceOfAnEditedAccount_IsZero_AsOnTheDesktop()
    {
        var s       = new Setup();
        var account = Existing(initial: 100m);
        s.Accounts.Accounts = [account];
        var editor = await s.LoadedAsync(account);

        editor.BalanceText = "";
        Assert.Null(editor.BalanceError);
        await editor.SaveCommand.ExecuteAsync(null);

        var adjustment = Assert.Single(s.Transactions.Added);
        Assert.Equal(100m, adjustment.Amount);
        Assert.True(adjustment.IsDebit);
    }

    [Fact]
    public async Task WhenTheBalanceAdjustmentCannotBeSaved_TheErrorIsSaid_AndTheFormStaysOpen()
    {
        var s       = new Setup();
        var account = Existing(initial: 100m);
        s.Accounts.Accounts = [account];
        s.Transactions.FailsToAdd = true;
        var editor = await s.LoadedAsync(account);

        editor.BalanceText = "130";
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Failed to adjust the balance. Please try again.", editor.SaveError);
        Assert.Equal(0, s.Saved);

        s.Transactions.FailsToAdd = false;
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Null(editor.SaveError);
        Assert.Equal(30m, Assert.Single(s.Transactions.Added).Amount);   // the difference is still counted from the balance that was read
        Assert.Equal(1, s.Saved);
    }

    // ── Failures, cancelling, the icon ──────────────────────────────────────────────────

    [Fact]
    public async Task WhenTheAccountCannotBeSaved_TheErrorIsSaid_AndTheFormStaysOpen()
    {
        var s = new Setup();
        s.Accounts.FailsToAdd = true;
        var editor = await s.LoadedAsync();
        editor.Name = "Main";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];

        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Equal("Failed to save account. Please try again.", editor.SaveError);
        Assert.Equal(0, s.Saved);
        Assert.False(editor.IsSaving);
        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task SavingAgain_AfterAFailure_ClearsTheError()
    {
        var s = new Setup();
        s.Accounts.FailsToAdd = true;
        var editor = await s.LoadedAsync();
        editor.Name = "Main";
        editor.SelectedCurrency = editor.AvailableCurrencies[0];
        await editor.SaveCommand.ExecuteAsync(null);

        s.Accounts.FailsToAdd = false;
        await editor.SaveCommand.ExecuteAsync(null);

        Assert.Null(editor.SaveError);
        Assert.Equal(1, s.Saved);
    }

    [Fact]
    public async Task Cancel_ClosesTheFormWithoutSaving()
    {
        var s = new Setup();
        var editor = await s.LoadedAsync();
        editor.Name = "Main";

        editor.CancelCommand.Execute(null);

        Assert.Equal(1, s.Cancelled);
        Assert.Equal(0, s.Saved);
        Assert.Empty(s.Accounts.Added);
    }

    [Fact]
    public async Task APredefinedIcon_IsChosenAndChosenAgainToTakeItOff()
    {
        var editor = await new Setup().LoadedAsync();

        editor.SelectIconCommand.Execute("house");
        Assert.Equal("house", editor.Icon);
        Assert.False(editor.IsEmojiIconSelected);

        editor.SelectIconCommand.Execute("house");
        Assert.Null(editor.Icon);
    }

    [Fact]
    public async Task AnEmoji_IsAcceptedAsTheIcon()
    {
        var editor = await new Setup().LoadedAsync();
        editor.OpenEmojiInputCommand.Execute(null);
        Assert.True(editor.IsEmojiInputVisible);

        editor.EmojiInput = " 🎁 ";
        editor.ConfirmEmojiCommand.Execute(null);

        Assert.Equal("🎁", editor.Icon);
        Assert.True(editor.IsEmojiIconSelected);
        Assert.False(editor.IsEmojiInputVisible);
        Assert.Null(editor.EmojiError);
    }

    [Fact]
    public async Task ATextThatIsNotAnEmoji_IsRefused()
    {
        var editor = await new Setup().LoadedAsync();
        editor.OpenEmojiInputCommand.Execute(null);

        editor.EmojiInput = "abc";
        editor.ConfirmEmojiCommand.Execute(null);

        Assert.Equal("Please enter an emoji character.", editor.EmojiError);
        Assert.Null(editor.Icon);
        Assert.True(editor.IsEmojiInputVisible);
    }

    [Fact]
    public async Task AnEmptyEmojiField_TakesTheIconOff_AndCancellingLeavesItAlone()
    {
        var editor = await new Setup().LoadedAsync();
        editor.SelectIconCommand.Execute("card");

        editor.OpenEmojiInputCommand.Execute(null);
        editor.CancelEmojiInputCommand.Execute(null);
        Assert.Equal("card", editor.Icon);
        Assert.False(editor.IsEmojiInputVisible);

        editor.OpenEmojiInputCommand.Execute(null);
        editor.EmojiInput = "";
        editor.ConfirmEmojiCommand.Execute(null);
        Assert.Null(editor.Icon);
    }
}
