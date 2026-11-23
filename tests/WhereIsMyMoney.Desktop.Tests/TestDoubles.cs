using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Desktop.Tests;

internal sealed class FakeCurrencyAgent(IReadOnlyList<Currency> currencies) : ICurrencyAgent
{
    public Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync() =>
        Task.FromResult(Result<IReadOnlyList<Currency>>.Success(currencies));
}

internal sealed class FakeCategoryAgent(IReadOnlyList<Category> categories) : ICategoryAgent
{
    public List<Category> Added { get; } = [];

    public int FetchAllCalls { get; private set; }

    public Task<Result<IReadOnlyList<Category>>> FetchAllAsync()
    {
        FetchAllCalls++;
        return Task.FromResult(Result<IReadOnlyList<Category>>.Success(categories));
    }

    public Task<Result> AddAsync(Category category)
    {
        Added.Add(category);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<int>> CountTransactionsAsync(Guid categoryId) => throw new NotImplementedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() => throw new NotImplementedException();
    public Task<Result> UpdateAsync(Category category) => throw new NotImplementedException();
    public Task<Result> DeleteAsync(Category category) => throw new NotImplementedException();
    public Task<Result> ArchiveAsync(Category category) => throw new NotImplementedException();
    public Task<Result> UnarchiveAsync(Category category) => throw new NotImplementedException();
}

internal sealed class FakeCounterpartyAgent(IReadOnlyList<Counterparty> counterparties) : ICounterpartyAgent
{
    public List<Counterparty> Added { get; } = [];

    public int FetchAllCalls { get; private set; }

    public Task<Result<IReadOnlyList<Counterparty>>> FetchAllAsync()
    {
        FetchAllCalls++;
        return Task.FromResult(Result<IReadOnlyList<Counterparty>>.Success(counterparties));
    }

    public Task<Result> AddAsync(Counterparty counterparty)
    {
        Added.Add(counterparty);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<int>> CountTransactionsAsync(Guid id) => throw new NotImplementedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() => throw new NotImplementedException();
    public Task<Result> UpdateAsync(Counterparty counterparty) => throw new NotImplementedException();
    public Task<Result> DeleteAsync(Counterparty counterparty) => throw new NotImplementedException();
    public Task<Result> ArchiveAsync(Counterparty counterparty) => throw new NotImplementedException();
    public Task<Result> UnarchiveAsync(Counterparty counterparty) => throw new NotImplementedException();
}

internal sealed class FakeTagAgent(IReadOnlyList<Tag> tags) : ITagAgent
{
    public List<Tag> Added { get; } = [];

    /// <summary>When set, the next AddAsync fails with this error.</summary>
    public Exception? FailNextAddWith { get; set; }

    public Task<Result<IReadOnlyList<Tag>>> FetchAllAsync() =>
        Task.FromResult(Result<IReadOnlyList<Tag>>.Success(tags));

    /// <summary>When set, the AddAsync call with this number (1-based, counted over the agent's life) fails once.</summary>
    public int? FailAddCall { get; set; }

    private int _addCalls;

    public Task<Result> AddAsync(Tag tag)
    {
        _addCalls++;
        if (_addCalls == FailAddCall)
            return Task.FromResult(Result.Failure(new InvalidOperationException("second failed")));
        if (FailNextAddWith is { } error)
        {
            FailNextAddWith = null;
            return Task.FromResult(Result.Failure(error));
        }
        Added.Add(tag);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<int>> CountTransactionsAsync(Guid id) => throw new NotImplementedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchTransactionCountsAsync() => throw new NotImplementedException();
    public Task<Result> UpdateAsync(Tag tag) => throw new NotImplementedException();
    public Task<Result> DeleteAsync(Tag tag) => throw new NotImplementedException();
    public Task<Result> ArchiveAsync(Tag tag) => throw new NotImplementedException();
    public Task<Result> UnarchiveAsync(Tag tag) => throw new NotImplementedException();
}

internal sealed class FakeTransactionAgent : ITransactionAgent
{
    public List<Transaction> Added   { get; } = [];
    public List<Transaction> Updated { get; } = [];
    public List<(Transaction Debit, Transaction Credit)> AddedTransfers   { get; } = [];
    public List<(Transaction Debit, Transaction Credit)> UpdatedTransfers { get; } = [];

    /// <summary>When set, AddTransferAsync and UpdateTransferAsync fail with this error.</summary>
    public Exception? TransferError { get; set; }

    public Task<Result> AddAsync(Transaction transaction)
    {
        Added.Add(transaction);
        return Task.FromResult(Result.Success());
    }

    public Task<Result<IReadOnlyList<Transaction>>> FetchByAccountAsync(Guid accountId) => throw new NotImplementedException();
    public Task<Result<IReadOnlyList<Transaction>>> FetchPagedByAccountAsync(Guid accountId, int skip, int take) => throw new NotImplementedException();
    public Task<Result<Transaction?>> FetchByIdAsync(Guid id) => throw new NotImplementedException();
    public Task<Result<IReadOnlyDictionary<Guid, Guid>>> FetchAccountIdsAsync(IReadOnlyCollection<Guid> transactionIds) => throw new NotImplementedException();
    public Task<Result<IReadOnlyDictionary<Guid, decimal>>> FetchTransactionSumsByAccountAsync() => throw new NotImplementedException();
    public Task<Result> UpdateAsync(Transaction transaction)
    {
        Updated.Add(transaction);
        return Task.FromResult(Result.Success());
    }
    public Task<Result> DeleteAsync(Transaction transaction) => throw new NotImplementedException();
    public Task<Result> AddTransferAsync(Transaction debit, Transaction credit)
    {
        if (TransferError is { } error) return Task.FromResult(Result.Failure(error));
        AddedTransfers.Add((debit, credit));
        return Task.FromResult(Result.Success());
    }

    public Task<Result> UpdateTransferAsync(Transaction debit, Transaction credit)
    {
        if (TransferError is { } error) return Task.FromResult(Result.Failure(error));
        UpdatedTransfers.Add((debit, credit));
        return Task.FromResult(Result.Success());
    }
    public Task<Result<int>> CountByCategoryAsync(Guid categoryId) => throw new NotImplementedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCategoryAsync() => throw new NotImplementedException();
    public Task<Result<int>> CountByCounterpartyAsync(Guid counterpartyId) => throw new NotImplementedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByCounterpartyAsync() => throw new NotImplementedException();
    public Task<Result<int>> CountByTagAsync(Guid tagId) => throw new NotImplementedException();
    public Task<Result<IReadOnlyDictionary<Guid, int>>> FetchCountsByTagAsync() => throw new NotImplementedException();
}
