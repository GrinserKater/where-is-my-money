using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

public class TransactionTagsTests : IDisposable
{
    private readonly SqliteConnection  _connection;
    private readonly AppDbContext      _context;
    private readonly ITransactionAgent _agent;

    private readonly Guid _accountId = Guid.CreateVersion7();
    private readonly List<Guid> _tagIds = [];

    public TransactionTagsTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _agent   = new TransactionAgent(new TransactionRepository(_context));

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = _accountId, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 });
        for (var i = 0; i < 7; i++)
        {
            var tag = new TagEntity { Id = Guid.CreateVersion7(), Name = $"tag{i}" };
            _tagIds.Add(tag.Id);
            _context.Add(tag);
        }
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Transaction Build(IEnumerable<Guid> tagIds)
    {
        var date = DateTimeOffset.UtcNow;
        return new()
        {
            Id                  = Guid.CreateVersion7(),
            AccountId           = _accountId,
            Type                = TransactionType.Expense,
            Amount              = 10m,
            ConvertedAmount     = 10m,
            Currency            = new Currency { Code = "EUR", Name = "Euro" },
            AccountCurrencyCode = "EUR",
            ExchangeRate        = 1m,
            TagIds              = tagIds.ToList(),
            TransactionDate     = date,
            IsDebit             = true,
            CreatedAt           = date,
            UpdatedAt           = date,
        };
    }

    [Fact]
    public async Task AddAsync_StoresUpToFiveTags_AndReadsThemBack()
    {
        var tx = Build(_tagIds.Take(5));

        var result = await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        var loaded = (await _agent.FetchByAccountAsync(_accountId)).Value!.Single();
        Assert.Equivalent(_tagIds.Take(5), loaded.TagIds);
    }

    [Fact]
    public async Task AddAsync_RejectsASixthTag_WithAMessage_AndStoresNothing()
    {
        var result = await _agent.AddAsync(Build(_tagIds.Take(6)));

        Assert.False(result.IsSuccess);
        Assert.IsType<InvalidOperationException>(result.Error);
        Assert.Equal("A transaction can have at most 5 tags.", result.Error!.Message);
        Assert.Empty((await _agent.FetchByAccountAsync(_accountId)).Value!);
    }

    [Fact]
    public async Task UpdateAsync_RejectsASixthTag_AndKeepsTheStoredTags()
    {
        var tx = Build(_tagIds.Take(5));
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(tx with { TagIds = _tagIds.Take(6).ToList() });
        _context.ChangeTracker.Clear();

        Assert.False(result.IsSuccess);
        var loaded = (await _agent.FetchByIdAsync(tx.Id)).Value!;
        Assert.Equivalent(_tagIds.Take(5), loaded.TagIds);
    }

    [Fact]
    public async Task AddAsync_CountsRepeatedIdsOnce()
    {
        var tx = Build([_tagIds[0], _tagIds[0], _tagIds[1], _tagIds[1], _tagIds[2], _tagIds[2]]);

        var result = await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        var loaded = (await _agent.FetchByIdAsync(tx.Id)).Value!;
        Assert.Equivalent(_tagIds.Take(3), loaded.TagIds);
    }

    [Fact]
    public async Task UpdateAsync_ChangesTheTagSet()
    {
        var tx = Build(_tagIds.Take(2));
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(tx with { TagIds = [_tagIds[1], _tagIds[4]] });
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        var loaded = (await _agent.FetchByIdAsync(tx.Id)).Value!;
        Assert.Equivalent(new[] { _tagIds[1], _tagIds[4] }, loaded.TagIds);
    }

    [Fact]
    public async Task UpdateAsync_OfATransactionFetchedFromTheList_KeepsItsTags()
    {
        var tx = Build(_tagIds.Take(3));
        await _agent.AddAsync(tx);
        _context.ChangeTracker.Clear();
        var fromList = (await _agent.FetchByAccountAsync(_accountId)).Value!.Single();
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(fromList with { Amount = 25m });
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        var loaded = (await _agent.FetchByIdAsync(tx.Id)).Value!;
        Assert.Equal(25m, loaded.Amount);
        Assert.Equivalent(_tagIds.Take(3), loaded.TagIds);
    }

    [Fact]
    public async Task CountByTagAsync_And_FetchCountsByTagAsync_CountTransactions()
    {
        await _agent.AddAsync(Build([_tagIds[0], _tagIds[1]]));
        await _agent.AddAsync(Build([_tagIds[0]]));

        Assert.Equal(2, (await _agent.CountByTagAsync(_tagIds[0])).Value);
        var counts = (await _agent.FetchCountsByTagAsync()).Value!;
        Assert.Equal(2, counts[_tagIds[0]]);
        Assert.Equal(1, counts[_tagIds[1]]);
    }
}
