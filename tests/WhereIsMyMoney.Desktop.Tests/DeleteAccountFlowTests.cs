using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>An agent of the accounts that follows the real one, except where a test makes the description or the deletion fail.</summary>
internal sealed class SteerableAccountAgent(IAccountAgent real) : IAccountAgent
{
    public Func<Task<Result<AccountDeletionInfo>>>? OnDescribe { get; set; }
    public Func<Task<Result>>?                      OnDelete   { get; set; }
    public int Deleted { get; private set; }

    public Task<Result<IReadOnlyList<Account>>> FetchAllAccountsAsync() => real.FetchAllAccountsAsync();
    public Task<Result<Account?>> FetchAccountByIdAsync(Guid id) => real.FetchAccountByIdAsync(id);
    public Task<Result> AddAccountAsync(Account account) => real.AddAccountAsync(account);
    public Task<Result> UpdateAccountAsync(Account account) => real.UpdateAccountAsync(account);
    public Task<Result> ReorderAccountsAsync(IReadOnlyList<Account> accounts) => real.ReorderAccountsAsync(accounts);

    public Task<Result<AccountDeletionInfo>> DescribeDeletionAsync(Guid accountId) =>
        OnDescribe is { } hook ? hook() : real.DescribeDeletionAsync(accountId);

    public async Task<Result> DeleteAccountAsync(Account account)
    {
        Deleted++;
        return OnDelete is { } hook ? await hook() : await real.DeleteAccountAsync(account);
    }
}

/// <summary>Deleting an account from the menu: the question first, then the deletion (or nothing).</summary>
public class DeleteAccountFlowTests
{
    private static IEnumerable<AccountRowViewModel> AllRows(MainViewModel vm) =>
        vm.Groups.SelectMany(g => g.Accounts).Concat(vm.HiddenAccounts).Concat(vm.ArchivedAccounts);

    private static AccountRowViewModel Row(MainViewModel vm, Guid id) => AllRows(vm).Single(r => r.Id == id);

    private static void Expense(TestDatabase db, Guid account, decimal amount)
    {
        var date = new DateTimeOffset(2026, 3, 14, 10, 0, 0, TimeSpan.Zero);
        db.Context.Add(new TransactionEntity
        {
            Id = Guid.CreateVersion7(), AccountId = account, Type = "Expense", Amount = amount, ConvertedAmount = amount,
            CurrencyCode = "EUR", AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true, TransactionDate = date,
            TransactionDateTicks = date.UtcTicks, CreatedAt = date, UpdatedAt = date,
        });
    }

    private static void Transfer(TestDatabase db, Guid from, Guid to, decimal amount)
    {
        var date  = new DateTimeOffset(2026, 3, 14, 10, 0, 0, TimeSpan.Zero);
        var outId = Guid.CreateVersion7();
        var inId  = Guid.CreateVersion7();
        TransactionEntity Leg(Guid account, bool debit, Guid id, Guid linked) => new()
        {
            Id = id, AccountId = account, Type = "Transfer", Amount = amount, ConvertedAmount = amount, CurrencyCode = "EUR",
            AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = debit, TransactionDate = date,
            TransactionDateTicks = date.UtcTicks, CreatedAt = date, UpdatedAt = date, LinkedTransactionId = linked,
        };
        db.Context.AddRange(Leg(from, true, outId, inId), Leg(to, false, inId, outId));
    }

    private static async Task<MainViewModel> OpenAsync(TestDatabase db, IAccountAgent? accounts = null)
    {
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
        var vm = db.CreateMainViewModel(accounts: accounts);
        await vm.LoadAsync();
        return vm;
    }

    private static int Accounts(TestDatabase db)     { db.Context.ChangeTracker.Clear(); return db.Context.Accounts.Count(); }
    private static int Transactions(TestDatabase db) { db.Context.ChangeTracker.Clear(); return db.Context.Transactions.Count(); }

    private static ConfirmDeleteAccountViewModel Question(MainViewModel vm) =>
        Assert.IsType<ConfirmDeleteAccountViewModel>(vm.ActiveOverlay);

    // ── The question ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Delete_AsksFirst_AndDeletesNothing()
    {
        using var db = new TestDatabase();
        Expense(db, db.AccountId, 5m);
        Expense(db, db.AccountId, 6m);
        var vm = await OpenAsync(db);

        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        var question = Question(vm);
        Assert.Equal("Delete the account \"Main\" and its 2 transactions? This cannot be undone.", question.Message);
        Assert.Equal((2, 2), (Accounts(db), Transactions(db)));
    }

    [Fact]
    public async Task TheMenuItem_Asks_ThroughTheCommandOfTheRow()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);

        Row(vm, db.AccountId).DeleteCommand!.Execute(null);

        for (var i = 0; i < 100 && vm.ActiveOverlay is null; i++) await Task.Delay(20);
        Assert.IsType<ConfirmDeleteAccountViewModel>(vm.ActiveOverlay);
        Assert.Equal(2, Accounts(db));
    }

    [Fact]
    public async Task AnAccountWithoutTransactions_IsAskedAboutToo_AndSaysSo()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);

        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        Assert.Equal("Delete the account \"Main\"? It has no transactions. This cannot be undone.", Question(vm).Message);
    }

    [Fact]
    public async Task TheQuestion_NamesTheAccountsWhoseLegsAreDeletedToo()
    {
        using var db = new TestDatabase();
        Expense(db, db.AccountId, 1m);
        Transfer(db, db.AccountId, db.SecondAccountId, 30m);
        var vm = await OpenAsync(db);

        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        Assert.Equal(
            "1 of them is a transfer: its other leg in the account Savings (1) is deleted too, and the balance of that account changes.",
            Question(vm).TransfersMessage);
    }

    // ── Cancel ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cancel_ClosesTheQuestion_AndChangesNothing()
    {
        using var db = new TestDatabase();
        Expense(db, db.AccountId, 5m);
        var vm = await OpenAsync(db);
        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        Question(vm).CancelCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Equal((2, 1), (Accounts(db), Transactions(db)));
        Assert.NotNull(AllRows(vm).SingleOrDefault(r => r.Id == db.AccountId));
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Escape_ClosesTheQuestion_AndChangesNothing()
    {
        using var db = new TestDatabase();
        Expense(db, db.AccountId, 5m);
        var vm = await OpenAsync(db);
        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        vm.CloseOverlayCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Equal((2, 1), (Accounts(db), Transactions(db)));
    }

    // ── Delete ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Delete_DeletesTheAccountItsTransactionsAndTheOtherLegs_AndTheSidebarFollows()
    {
        using var db = new TestDatabase();
        Expense(db, db.AccountId, 5m);
        Transfer(db, db.AccountId, db.SecondAccountId, 30m);
        var vm = await OpenAsync(db);
        Assert.Equal(30m, Row(vm, db.SecondAccountId).Balance);
        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        await Question(vm).ConfirmCommand.ExecuteAsync(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Equal((1, 0), (Accounts(db), Transactions(db)));   // the other leg went too
        Assert.Null(AllRows(vm).SingleOrDefault(r => r.Id == db.AccountId));
        Assert.Equal(0m, Row(vm, db.SecondAccountId).Balance);   // and its balance changed
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Delete_OfAnAccountWithoutTransactions_DeletesIt()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        await Question(vm).ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(1, Accounts(db));
        Assert.Null(AllRows(vm).SingleOrDefault(r => r.Id == db.AccountId));
    }

    [Theory]
    [InlineData("hidden")]
    [InlineData("archived")]
    public async Task AHiddenAndAnArchivedAccount_AreAskedAboutToo_AndDeletedOnConfirmation(string kind)
    {
        using var db = new TestDatabase();
        Expense(db, db.SecondAccountId, 4m);
        db.Context.SaveChanges();
        var entity = db.Context.Accounts.Single(a => a.Id == db.SecondAccountId);
        entity.IsHidden   = kind == "hidden";
        entity.IsArchived = kind == "archived";
        var vm = await OpenAsync(db);
        var row = kind == "hidden" ? vm.HiddenAccounts.Single() : vm.ArchivedAccounts.Single();

        await vm.DeleteAccountCommand.ExecuteAsync(row);
        Assert.Contains("\"Savings\" and its 1 transaction?", Question(vm).Message);
        Assert.Equal(2, Accounts(db));

        await Question(vm).ConfirmCommand.ExecuteAsync(null);

        Assert.Equal((1, 0), (Accounts(db), Transactions(db)));
    }

    // ── What goes wrong ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WhenTheDescriptionCannotBeRead_ThereIsAMessage_AndNoQuestion()
    {
        using var db = new TestDatabase();
        var agent = new SteerableAccountAgent(new AccountAgent(new AccountRepository(db.Context)))
        {
            OnDescribe = () => Task.FromResult(Result<AccountDeletionInfo>.Failure(new InvalidOperationException("boom"))),
        };
        var vm = await OpenAsync(db, agent);

        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        Assert.Null(vm.ActiveOverlay);
        Assert.Equal("Failed to read the account. Please try again.", vm.Error);
        Assert.Equal(0, agent.Deleted);
        Assert.Equal(2, Accounts(db));
    }

    [Fact]
    public async Task WhenTheDeletionFails_ThereIsAMessage_AndTheAccountStays()
    {
        using var db = new TestDatabase();
        Expense(db, db.AccountId, 5m);
        var agent = new SteerableAccountAgent(new AccountAgent(new AccountRepository(db.Context)))
        {
            OnDelete = () => Task.FromResult(Result.Failure(new InvalidOperationException("boom"))),
        };
        var vm = await OpenAsync(db, agent);
        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, db.AccountId));

        await Question(vm).ConfirmCommand.ExecuteAsync(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Equal("Failed to delete account. Please try again.", vm.Error);
        Assert.Equal((2, 1), (Accounts(db), Transactions(db)));
    }

    // ── When it is available ────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheCommand_IsNotAvailableWhileAnotherWindowIsOpen_AndTellsTheMenuWhenItChanges()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        var row = Row(vm, db.AccountId);
        var changes = 0;
        vm.DeleteAccountCommand.CanExecuteChanged += (_, _) => changes++;
        Assert.True(vm.DeleteAccountCommand.CanExecute(row));

        vm.ActiveOverlay = new TagManagementViewModel(db.Tags, () => { });
        Assert.False(vm.DeleteAccountCommand.CanExecute(row));
        Assert.Equal(1, changes);

        vm.ActiveOverlay = null;
        Assert.True(vm.DeleteAccountCommand.CanExecute(row));
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task WhileTheDescriptionIsBeingRead_TheCommandCannotBeStartedAgain()
    {
        using var db = new TestDatabase();
        var gate = new TaskCompletionSource<Result<AccountDeletionInfo>>();
        var agent = new SteerableAccountAgent(new AccountAgent(new AccountRepository(db.Context))) { OnDescribe = () => gate.Task };
        var vm = await OpenAsync(db, agent);
        var row = Row(vm, db.AccountId);

        var running = vm.DeleteAccountCommand.ExecuteAsync(row);

        Assert.False(vm.DeleteAccountCommand.CanExecute(row));
        gate.SetResult(Result<AccountDeletionInfo>.Success(new AccountDeletionInfo(0, [])));
        await running;
        Assert.IsType<ConfirmDeleteAccountViewModel>(vm.ActiveOverlay);
    }

    // ── The menus ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void EveryMenuThatDeletesAnAccount_UsesTheCommandOfTheRow()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "WhereIsMyMoney.Desktop", "Views", "AccountsView.axaml")))
            dir = dir.Parent;
        var xaml = File.ReadAllText(Path.Combine(dir!.FullName, "src", "WhereIsMyMoney.Desktop", "Views", "AccountsView.axaml"));

        var items = System.Text.RegularExpressions.Regex.Matches(xaml, "<MenuItem Header=\"Delete account\"[^>]*?Command=\"\\{Binding DeleteCommand\\}\"", System.Text.RegularExpressions.RegexOptions.Singleline);

        Assert.Equal(2, items.Count);   // the menu of an account in a group, and the one of a hidden or an archived account
        Assert.DoesNotContain("Header=\"Delete account\"", xaml.Replace(items[0].Value, "").Replace(items[1].Value, ""));
    }
}
