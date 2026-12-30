using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.ViewModels.Tests;

public class AccountListViewModelTests
{
    private static Account AnAccount(string name, string currencyCode) =>
        new() { Id = Guid.NewGuid(), Name = name, Currency = new Currency { Code = currencyCode, Name = currencyCode } };

    [Fact]
    public void ANewList_IsLoading_AndShowsNothingElse()
    {
        var list = new AccountListViewModel(new FakeAccountAgent(), () => Task.CompletedTask);

        Assert.True(list.IsLoading);
        Assert.False(list.HasError);
        Assert.False(list.IsEmpty);
        Assert.Empty(list.Accounts);
    }

    [Fact]
    public async Task Load_PreparesTheDatabase_BeforeItReadsTheAccounts()
    {
        var steps = new List<string>();
        var agent = new FakeAccountAgent { OnFetch = () => steps.Add("read") };
        var list  = new AccountListViewModel(agent, () => { steps.Add("prepare"); return Task.CompletedTask; });

        await list.LoadCommand.ExecuteAsync(null);

        Assert.Equal(["prepare", "read"], steps);
    }

    [Fact]
    public async Task Load_ListsTheAccounts_InTheOrderOfTheAgent()
    {
        var agent = new FakeAccountAgent { Accounts = [AnAccount("Main", "PLN"), AnAccount("Savings", "EUR")] };
        var list  = new AccountListViewModel(agent, () => Task.CompletedTask);

        await list.LoadCommand.ExecuteAsync(null);

        Assert.Equal([new AccountListItem("Main", "PLN"), new AccountListItem("Savings", "EUR")], list.Accounts);
        Assert.False(list.IsLoading);
        Assert.False(list.HasError);
        Assert.False(list.IsEmpty);
    }

    [Fact]
    public async Task Load_WithoutAccounts_SaysThatThereIsNone()
    {
        var list = new AccountListViewModel(new FakeAccountAgent(), () => Task.CompletedTask);

        await list.LoadCommand.ExecuteAsync(null);

        Assert.True(list.IsEmpty);
        Assert.False(list.IsLoading);
        Assert.False(list.HasError);
    }

    [Fact]
    public async Task Load_WhenTheAccountsCannotBeRead_ShowsTheError_AndNoAccounts()
    {
        var agent = new FakeAccountAgent { Fails = true };
        var list  = new AccountListViewModel(agent, () => Task.CompletedTask);

        await list.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Failed to read the accounts. Please try again.", list.Error);
        Assert.True(list.HasError);
        Assert.False(list.IsLoading);
        Assert.False(list.IsEmpty);
        Assert.Empty(list.Accounts);
    }

    [Fact]
    public async Task Load_WhenTheDatabaseCannotBePrepared_ShowsTheError_AndDoesNotReadTheAccounts()
    {
        var agent = new FakeAccountAgent();
        var list  = new AccountListViewModel(agent, () => throw new InvalidOperationException("no space left"));

        await list.LoadCommand.ExecuteAsync(null);

        Assert.Equal("Failed to open the database. Please try again.", list.Error);
        Assert.False(list.IsLoading);
        Assert.False(list.IsEmpty);
        Assert.Equal(0, agent.Fetches);
    }

    [Fact]
    public async Task Load_AfterAnError_TriesAgain_AndClearsTheError()
    {
        var agent = new FakeAccountAgent { Fails = true };
        var list  = new AccountListViewModel(agent, () => Task.CompletedTask);
        await list.LoadCommand.ExecuteAsync(null);

        agent.Fails    = false;
        agent.Accounts = [AnAccount("Main", "PLN")];
        await list.LoadCommand.ExecuteAsync(null);

        Assert.False(list.HasError);
        Assert.Null(list.Error);
        Assert.Single(list.Accounts);
        Assert.False(list.IsEmpty);
    }

    [Fact]
    public async Task Load_Twice_DoesNotListTheAccountsTwice()
    {
        var agent = new FakeAccountAgent { Accounts = [AnAccount("Main", "PLN")] };
        var list  = new AccountListViewModel(agent, () => Task.CompletedTask);

        await list.LoadCommand.ExecuteAsync(null);
        await list.LoadCommand.ExecuteAsync(null);

        Assert.Single(list.Accounts);
    }

    [Fact]
    public async Task Load_WhileThePrepareIsRunning_IsLoading_AndNotEmpty()
    {
        var gate  = new TaskCompletionSource();
        var list  = new AccountListViewModel(new FakeAccountAgent(), () => gate.Task);

        var loading = list.LoadCommand.ExecuteAsync(null);

        Assert.True(list.IsLoading);
        Assert.False(list.IsEmpty);

        gate.SetResult();
        await loading;

        Assert.False(list.IsLoading);
        Assert.True(list.IsEmpty);
    }

    [Fact]
    public async Task Load_RaisesThePropertiesTheScreenBindsTo()
    {
        var changed = new List<string?>();
        var list    = new AccountListViewModel(new FakeAccountAgent { Fails = true }, () => Task.CompletedTask);
        list.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await list.LoadCommand.ExecuteAsync(null);

        Assert.Contains(nameof(AccountListViewModel.IsLoading), changed);
        Assert.Contains(nameof(AccountListViewModel.Error), changed);
        Assert.Contains(nameof(AccountListViewModel.HasError), changed);
        Assert.Contains(nameof(AccountListViewModel.IsEmpty), changed);
    }

    /// <summary>An agent that gives the accounts it was given, or fails; the other operations are not used by the list.</summary>
    private sealed class FakeAccountAgent : IAccountAgent
    {
        public IReadOnlyList<Account> Accounts { get; set; } = [];
        public bool    Fails   { get; set; }
        public int     Fetches { get; private set; }
        public Action? OnFetch { get; set; }

        public Task<Result<IReadOnlyList<Account>>> FetchAllAccountsAsync()
        {
            Fetches++;
            OnFetch?.Invoke();
            return Task.FromResult(Fails
                ? Result<IReadOnlyList<Account>>.Failure(new InvalidOperationException("the database is broken"))
                : Result<IReadOnlyList<Account>>.Success(Accounts));
        }

        public Task<Result<Account?>> FetchAccountByIdAsync(Guid id)               => throw new NotSupportedException();
        public Task<Result> AddAccountAsync(Account account)                       => throw new NotSupportedException();
        public Task<Result> UpdateAccountAsync(Account account)                    => throw new NotSupportedException();
        public Task<Result<AccountDeletionInfo>> DescribeDeletionAsync(Guid id)    => throw new NotSupportedException();
        public Task<Result> DeleteAccountAsync(Account account)                    => throw new NotSupportedException();
        public Task<Result> ReorderAccountsAsync(IReadOnlyList<Account> accounts)  => throw new NotSupportedException();
    }
}
