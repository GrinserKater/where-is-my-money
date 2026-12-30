using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.ViewModels.Tests;

internal static class Failure
{
    public static Exception Error { get; } = new InvalidOperationException("the database is broken");
}

/// <summary>An agent that keeps the accounts in a list, or fails what the test says; the reordering is not used by the screens.</summary>
internal sealed class FakeAccountAgent : IAccountAgent
{
    public List<Account> Accounts { get; set; } = [];
    public bool    Fails        { get; set; }
    public bool    FailsToAdd   { get; set; }
    public bool    FailsToUpdate { get; set; }
    public bool    FailsToDescribe { get; set; }
    public bool    FailsToDelete { get; set; }
    public int     Fetches      { get; private set; }
    public Action? OnFetch      { get; set; }
    public List<Account> Added   { get; } = [];
    public List<Account> Updated { get; } = [];
    public List<Account> Deleted { get; } = [];
    public AccountDeletionInfo DeletionInfo { get; set; } = new(0, []);

    public Task<Result<IReadOnlyList<Account>>> FetchAllAccountsAsync()
    {
        Fetches++;
        OnFetch?.Invoke();
        return Task.FromResult(Fails
            ? Result<IReadOnlyList<Account>>.Failure(Failure.Error)
            : Result<IReadOnlyList<Account>>.Success(Accounts.ToList()));
    }

    public Task<Result<Account?>> FetchAccountByIdAsync(Guid id) => throw new NotSupportedException();

    public Task<Result> AddAccountAsync(Account account)
    {
        if (FailsToAdd)
            return Task.FromResult(Result.Failure(Failure.Error));
        Added.Add(account);
        Accounts.Add(account);
        return Task.FromResult(Result.Success());
    }

    public Task<Result> UpdateAccountAsync(Account account)
    {
        if (FailsToUpdate)
            return Task.FromResult(Result.Failure(Failure.Error));
        Updated.Add(account);
        var index = Accounts.FindIndex(a => a.Id == account.Id);
        if (index >= 0)
            Accounts[index] = account;
        return Task.FromResult(Result.Success());
    }

    public Task<Result<AccountDeletionInfo>> DescribeDeletionAsync(Guid accountId) => Task.FromResult(FailsToDescribe
        ? Result<AccountDeletionInfo>.Failure(Failure.Error)
        : Result<AccountDeletionInfo>.Success(DeletionInfo));

    public Task<Result> DeleteAccountAsync(Account account)
    {
        if (FailsToDelete)
            return Task.FromResult(Result.Failure(Failure.Error));
        Deleted.Add(account);
        Accounts.RemoveAll(a => a.Id == account.Id);
        return Task.FromResult(Result.Success());
    }

    public Task<Result> ReorderAccountsAsync(IReadOnlyList<Account> accounts) => throw new NotSupportedException();
}

internal sealed class FakeGroupAgent : IAccountGroupAgent
{
    public List<AccountGroup> Groups { get; set; } = [];
    public bool FailsToFetch { get; set; }
    public bool FailsToAdd   { get; set; }
    public List<AccountGroup> Added { get; } = [];

    public Task<Result<IReadOnlyList<AccountGroup>>> FetchAllAsync() => Task.FromResult(FailsToFetch
        ? Result<IReadOnlyList<AccountGroup>>.Failure(Failure.Error)
        : Result<IReadOnlyList<AccountGroup>>.Success(Groups.ToList()));

    public Task<Result> AddAsync(AccountGroup group)
    {
        if (FailsToAdd)
            return Task.FromResult(Result.Failure(Failure.Error));
        Added.Add(group);
        Groups.Add(group);
        return Task.FromResult(Result.Success());
    }

    public Task<Result> UpdateAsync(AccountGroup group) => throw new NotSupportedException();
    public Task<Result> DeleteAsync(AccountGroup group) => throw new NotSupportedException();
}

internal sealed class FakeCurrencyAgent : ICurrencyAgent
{
    public List<Currency> Currencies { get; set; } = [new Currency { Code = "PLN", Name = "Polish złoty" }, new Currency { Code = "EUR", Name = "Euro" }];
    public bool Fails { get; set; }

    public Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync() => Task.FromResult(Fails
        ? Result<IReadOnlyList<Currency>>.Failure(Failure.Error)
        : Result<IReadOnlyList<Currency>>.Success(Currencies.ToList()));
}

/// <summary>An agent that gives the sums of the transactions of the accounts and keeps what is added; the rest is not used by the account screens.</summary>
internal sealed class FakeTransactionAgent : ITransactionAgent
{
    public Dictionary<Guid, decimal> Sums { get; } = [];
    public bool FailsToSum { get; set; }
    public bool FailsToAdd { get; set; }
    public List<Transaction> Added { get; } = [];

    public Task<Result<IReadOnlyDictionary<Guid, decimal>>> FetchTransactionSumsByAccountAsync() => Task.FromResult(FailsToSum
        ? Result<IReadOnlyDictionary<Guid, decimal>>.Failure(Failure.Error)
        : Result<IReadOnlyDictionary<Guid, decimal>>.Success(new Dictionary<Guid, decimal>(Sums)));

    public Task<Result> AddAsync(Transaction transaction)
    {
        if (FailsToAdd)
            return Task.FromResult(Result.Failure(Failure.Error));
        Added.Add(transaction);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<IReadOnlyList<Transaction>>> FetchByAccountAsync(Guid accountId) => throw new NotSupportedException();
    public Task<Result<IReadOnlyList<Transaction>>> FetchPagedByAccountAsync(Guid accountId, int skip, int take) => throw new NotSupportedException();
    public Task<Result<Transaction?>> FetchByIdAsync(Guid id) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, Guid>>> FetchAccountIdsAsync(IReadOnlyCollection<Guid> transactionIds) => throw new NotSupportedException();
    public Task<Result> UpdateAsync(Transaction transaction) => throw new NotSupportedException();
    public Task<Result> DeleteAsync(Transaction transaction) => throw new NotSupportedException();
    public Task<Result> AddTransferAsync(Transaction debit, Transaction credit) => throw new NotSupportedException();
    public Task<Result> UpdateTransferAsync(Transaction debit, Transaction credit) => throw new NotSupportedException();
    public Task<Result<int>> CountByCategoryAsync(Guid categoryId) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCategoryAsync() => throw new NotSupportedException();
    public Task<Result<int>> CountByCounterpartyAsync(Guid counterpartyId) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCounterpartyAsync() => throw new NotSupportedException();
    public Task<Result<int>> CountByTagAsync(Guid tagId) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByTagAsync() => throw new NotSupportedException();
}

internal static class Lists
{
    /// <summary>A list of accounts on the given agent; the groups and the transactions are those of a database with none, unless they are given.</summary>
    public static AccountListViewModel Create(
        FakeAccountAgent accounts, Func<Task> prepare, FakeGroupAgent? groups = null, FakeTransactionAgent? transactions = null) =>
        new(accounts, groups ?? new FakeGroupAgent(), transactions ?? new FakeTransactionAgent(), prepare);
}
