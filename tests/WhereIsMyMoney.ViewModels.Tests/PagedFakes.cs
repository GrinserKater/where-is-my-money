using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.ViewModels.Tests;

/// <summary>An agent that gives the transactions of one account in pages, as the real one does; the rest is not used by the account screen.</summary>
internal sealed class PagedTransactionAgent : ITransactionAgent
{
    public List<Transaction> Transactions { get; set; } = [];
    public bool FailsToFetch { get; set; }
    public bool FailsToFindAccounts { get; set; }
    public Dictionary<Guid, Guid> AccountOfLeg { get; } = [];
    public List<(int Skip, int Take)> Requests { get; } = [];
    public Action? OnFetch { get; set; }

    /// <summary>What was added, updated and deleted; a change fails while <see cref="FailsToSave"/> is set.</summary>
    public List<Transaction> Added { get; } = [];
    public List<Transaction> Updated { get; } = [];
    public List<Transaction> Deleted { get; } = [];
    public bool FailsToSave { get; set; }

    /// <summary>While it is set, a change waits until the test completes it.</summary>
    public TaskCompletionSource? SaveGate { get; set; }

    private async Task<Result> Save(List<Transaction> list, Transaction transaction, Action apply)
    {
        if (SaveGate is { } gate)
            await gate.Task;
        if (FailsToSave)
            return Result.Failure(Failure.Error);
        list.Add(transaction);
        apply();
        return Result.Success();
    }

    /// <summary>While it is set, every request waits until the test completes it.</summary>
    public TaskCompletionSource? Gate { get; set; }

    public async Task<Result<IReadOnlyList<Transaction>>> FetchPagedByAccountAsync(Guid accountId, int skip, int take)
    {
        Requests.Add((skip, take));
        OnFetch?.Invoke();
        if (Gate is { } gate)
            await gate.Task;
        return FailsToFetch
            ? Result<IReadOnlyList<Transaction>>.Failure(Failure.Error)
            : Result<IReadOnlyList<Transaction>>.Success(Transactions.Where(t => t.AccountId == accountId).Skip(skip).Take(take).ToList());
    }

    public Task<Result<IReadOnlyDictionary<Guid, Guid>>> FetchAccountIdsAsync(IReadOnlyCollection<Guid> transactionIds) =>
        Task.FromResult(FailsToFindAccounts
            ? Result<IReadOnlyDictionary<Guid, Guid>>.Failure(Failure.Error)
            : Result<IReadOnlyDictionary<Guid, Guid>>.Success(
                AccountOfLeg.Where(p => transactionIds.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value)));

    /// <summary>All the transactions of an account; they cannot be read while <see cref="FailsToFetchAll"/> is set.</summary>
    public bool FailsToFetchAll { get; set; }

    /// <summary>While it is set, the reading of all the transactions of an account waits until the test completes it.</summary>
    public TaskCompletionSource? FetchAllGate { get; set; }

    public async Task<Result<IReadOnlyList<Transaction>>> FetchByAccountAsync(Guid accountId)
    {
        if (FetchAllGate is { } gate)
            await gate.Task;
        return FailsToFetchAll
            ? Result<IReadOnlyList<Transaction>>.Failure(Failure.Error)
            : Result<IReadOnlyList<Transaction>>.Success(Transactions.Where(t => t.AccountId == accountId).ToList());
    }
    public Task<Result<Transaction?>> FetchByIdAsync(Guid id) => Task.FromResult(FailsToFindById
        ? Result<Transaction?>.Failure(Failure.Error)
        : Result<Transaction?>.Success(Transactions.FirstOrDefault(t => t.Id == id)));
    public Task<Result> AddAsync(Transaction transaction) => Save(Added, transaction, () => Transactions.Insert(0, transaction));
    public Task<Result> UpdateAsync(Transaction transaction) =>
        Save(Updated, transaction, () =>
        {
            var index = Transactions.FindIndex(t => t.Id == transaction.Id);
            if (index >= 0)
                Transactions[index] = transaction;
        });
    public Task<Result> DeleteAsync(Transaction transaction) =>
        Save(Deleted, transaction, () => Transactions.RemoveAll(t => t.Id == transaction.Id || t.Id == transaction.LinkedTransactionId));

    /// <summary>The balance of an account is what its transactions add up to: the sums are worked out from <see cref="Transactions"/>; they fail while <see cref="FailsToSum"/> is set.</summary>
    public bool FailsToSum { get; set; }
    public int SumRequests { get; private set; }

    public Task<Result<IReadOnlyDictionary<Guid, decimal>>> FetchTransactionSumsByAccountAsync()
    {
        SumRequests++;
        return Task.FromResult(FailsToSum
            ? Result<IReadOnlyDictionary<Guid, decimal>>.Failure(Failure.Error)
            : Result<IReadOnlyDictionary<Guid, decimal>>.Success(
                Transactions.GroupBy(t => t.AccountId).ToDictionary(g => g.Key, g => g.Sum(t => t.IsDebit ? -t.ConvertedAmount : t.ConvertedAmount))));
    }
    /// <summary>The transfers that were added and updated, as (debit, credit); both legs are linked, as the real agent does.</summary>
    public List<(Transaction Debit, Transaction Credit)> AddedTransfers { get; } = [];
    public List<(Transaction Debit, Transaction Credit)> UpdatedTransfers { get; } = [];

    /// <summary>What a transfer is refused with (the agent refuses with an exception of its own, or with a failure of the storage).</summary>
    public Exception? TransferError { get; set; }

    public Task<Result> AddTransferAsync(Transaction debit, Transaction credit) => SaveTransfer(AddedTransfers, debit, credit, (d, c) =>
    {
        Transactions.Insert(0, d);
        Transactions.Insert(0, c);
    });

    public Task<Result> UpdateTransferAsync(Transaction debit, Transaction credit) => SaveTransfer(UpdatedTransfers, debit, credit, (d, c) =>
    {
        Transactions.RemoveAll(t => t.Id == d.Id || t.Id == c.Id);
        Transactions.Insert(0, d);
        Transactions.Insert(0, c);
    });

    private async Task<Result> SaveTransfer(
        List<(Transaction Debit, Transaction Credit)> list, Transaction debit, Transaction credit, Action<Transaction, Transaction> apply)
    {
        if (SaveGate is { } gate)
            await gate.Task;
        if (TransferError is not null)
            return Result.Failure(TransferError);
        if (FailsToSave)
            return Result.Failure(Failure.Error);

        var linkedDebit  = debit  with { LinkedTransactionId = credit.Id };
        var linkedCredit = credit with { LinkedTransactionId = debit.Id };
        list.Add((linkedDebit, linkedCredit));
        apply(linkedDebit, linkedCredit);
        return Result.Success();
    }

    /// <summary>Gives a transaction by its id (the other leg of a transfer); it fails while <see cref="FailsToFindById"/> is set.</summary>
    public bool FailsToFindById { get; set; }
    public Task<Result<int>> CountByCategoryAsync(Guid categoryId) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCategoryAsync() => throw new NotSupportedException();
    public Task<Result<int>> CountByCounterpartyAsync(Guid counterpartyId) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCounterpartyAsync() => throw new NotSupportedException();
    public Task<Result<int>> CountByTagAsync(Guid tagId) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByTagAsync() => throw new NotSupportedException();
}

internal sealed class NamesOfCategories : ICategoryAgent
{
    public List<Category> Categories { get; set; } = [];
    public bool Fails { get; set; }
    public int FetchAllCalls { get; private set; }

    public Task<Result<IReadOnlyList<Category>>> FetchAllAsync()
    {
        FetchAllCalls++;
        return Task.FromResult(Fails
            ? Result<IReadOnlyList<Category>>.Failure(Failure.Error)
            : Result<IReadOnlyList<Category>>.Success(Categories.ToList()));
    }

    public Task<Result<int>> CountTransactionsAsync(Guid id) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() => throw new NotSupportedException();
    public List<Category> Added { get; } = [];
    public bool FailsToAdd { get; set; }

    public Task<Result> AddAsync(Category item)
    {
        if (FailsToAdd)
            return Task.FromResult(Result.Failure(Failure.Error));
        Added.Add(item);
        Categories.Add(item);
        return Task.FromResult(Result.Success());
    }
    public Task<Result> UpdateAsync(Category item) => throw new NotSupportedException();
    public Task<Result> DeleteAsync(Category item) => throw new NotSupportedException();
    public Task<Result> ArchiveAsync(Category item) => throw new NotSupportedException();
    public Task<Result> UnarchiveAsync(Category item) => throw new NotSupportedException();
}

internal sealed class NamesOfCounterparties : ICounterpartyAgent
{
    public List<Counterparty> Counterparties { get; set; } = [];
    public bool Fails { get; set; }
    public int FetchAllCalls { get; private set; }

    public Task<Result<IReadOnlyList<Counterparty>>> FetchAllAsync()
    {
        FetchAllCalls++;
        return Task.FromResult(Fails
            ? Result<IReadOnlyList<Counterparty>>.Failure(Failure.Error)
            : Result<IReadOnlyList<Counterparty>>.Success(Counterparties.ToList()));
    }

    public Task<Result<int>> CountTransactionsAsync(Guid id) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() => throw new NotSupportedException();
    public List<Counterparty> Added { get; } = [];
    public bool FailsToAdd { get; set; }

    public Task<Result> AddAsync(Counterparty item)
    {
        if (FailsToAdd)
            return Task.FromResult(Result.Failure(Failure.Error));
        Added.Add(item);
        Counterparties.Add(item);
        return Task.FromResult(Result.Success());
    }
    public Task<Result> UpdateAsync(Counterparty item) => throw new NotSupportedException();
    public Task<Result> DeleteAsync(Counterparty item) => throw new NotSupportedException();
    public Task<Result> ArchiveAsync(Counterparty item) => throw new NotSupportedException();
    public Task<Result> UnarchiveAsync(Counterparty item) => throw new NotSupportedException();
}

internal sealed class FakeTagAgent : ITagAgent
{
    public List<Tag> Tags { get; set; } = [];
    public List<Tag> Added { get; } = [];
    public bool Fails { get; set; }
    public Exception? AddError { get; set; }

    public Task<Result<IReadOnlyList<Tag>>> FetchAllAsync() => Task.FromResult(Fails
        ? Result<IReadOnlyList<Tag>>.Failure(Failure.Error)
        : Result<IReadOnlyList<Tag>>.Success(Tags.ToList()));

    public Task<Result> AddAsync(Tag item)
    {
        if (AddError is not null)
            return Task.FromResult(Result.Failure(AddError));
        Added.Add(item);
        Tags.Add(item);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<int>> CountTransactionsAsync(Guid id) => throw new NotSupportedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() => throw new NotSupportedException();
    public Task<Result> UpdateAsync(Tag item) => throw new NotSupportedException();
    public Task<Result> DeleteAsync(Tag item) => throw new NotSupportedException();
    public Task<Result> ArchiveAsync(Tag item) => throw new NotSupportedException();
    public Task<Result> UnarchiveAsync(Tag item) => throw new NotSupportedException();
}
