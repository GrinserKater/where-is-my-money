using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

public class TagAgentTests : IDisposable
{
    private readonly SqliteConnection  _connection;
    private readonly AppDbContext      _context;
    private readonly ITagAgent         _agent;
    private readonly ITransactionAgent _transactionAgent;

    private readonly Guid _accountId = Guid.CreateVersion7();

    public TagAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();

        _transactionAgent = new TransactionAgent(new TransactionRepository(_context));
        _agent            = new TagAgent(new TagRepository(_context), _transactionAgent);

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = _accountId, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static Tag Build(string name = "holiday", bool isArchived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        IsArchived = isArchived,
    };

    private Transaction BuildTransaction(params Guid[] tagIds)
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
            TagIds              = tagIds,
            TransactionDate     = date,
            IsDebit             = true,
            CreatedAt           = date,
            UpdatedAt           = date,
        };
    }

    [Fact]
    public async Task FetchAllAsync_ReturnsMappedTags_WithArchivedFlag()
    {
        await _agent.AddAsync(Build("holiday"));
        await _agent.AddAsync(Build("work", isArchived: true));

        var result = await _agent.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.False(result.Value!.Single(t => t.Name == "holiday").IsArchived);
        Assert.True(result.Value!.Single(t => t.Name == "work").IsArchived);
    }

    [Fact]
    public async Task AddAsync_AcceptsANameOfExactlyTheMaximumLength()
    {
        var name = new string('a', Tag.MaxNameLength);

        var result = await _agent.AddAsync(Build(name));

        Assert.True(result.IsSuccess);
        Assert.Equal(name, (await _agent.FetchAllAsync()).Value!.Single().Name);
    }

    [Fact]
    public async Task AddAsync_RejectsANameLongerThanTheLimit_WithAMessage()
    {
        var result = await _agent.AddAsync(Build(new string('a', Tag.MaxNameLength + 1)));

        Assert.False(result.IsSuccess);
        Assert.IsType<InvalidOperationException>(result.Error);
        Assert.Equal("A tag name can have at most 25 characters.", result.Error!.Message);
        Assert.Empty((await _agent.FetchAllAsync()).Value!);
    }

    [Fact]
    public async Task AddAsync_RejectsAnEmptyName()
    {
        var result = await _agent.AddAsync(Build("   "));

        Assert.False(result.IsSuccess);
        Assert.Empty((await _agent.FetchAllAsync()).Value!);
    }

    [Fact]
    public async Task UpdateAsync_RenamesTheTag_AndRejectsATooLongName()
    {
        var tag = Build("holiday");
        await _agent.AddAsync(tag);

        var renamed = await _agent.UpdateAsync(tag with { Name = "trip" });
        var tooLong = await _agent.UpdateAsync(tag with { Name = new string('b', Tag.MaxNameLength + 1) });

        Assert.True(renamed.IsSuccess);
        Assert.False(tooLong.IsSuccess);
        Assert.Equal("trip", (await _agent.FetchAllAsync()).Value!.Single().Name);
    }

    [Fact]
    public async Task DeleteAsync_RemovesAnUnusedTag()
    {
        var tag = Build();
        await _agent.AddAsync(tag);

        var result = await _agent.DeleteAsync(tag);

        Assert.True(result.IsSuccess);
        Assert.Empty((await _agent.FetchAllAsync()).Value!);
    }

    [Fact]
    public async Task DeleteAsync_ArchivesATagUsedByATransaction_AndTheTransactionKeepsIt()
    {
        var tag = Build();
        await _agent.AddAsync(tag);
        var tx = BuildTransaction(tag.Id);
        Assert.True((await _transactionAgent.AddAsync(tx)).IsSuccess);
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(tag);

        Assert.True(result.IsSuccess);
        Assert.True((await _agent.FetchAllAsync()).Value!.Single().IsArchived);
        var stored = (await _transactionAgent.FetchByIdAsync(tx.Id)).Value!;
        Assert.Equal([tag.Id], stored.TagIds);
    }

    [Fact]
    public async Task UnarchiveAsync_RestoresAnArchivedTag()
    {
        var tag = Build(isArchived: true);
        await _agent.AddAsync(tag);

        var result = await _agent.UnarchiveAsync(tag);

        Assert.True(result.IsSuccess);
        Assert.False((await _agent.FetchAllAsync()).Value!.Single().IsArchived);
    }

    [Fact]
    public async Task CountTransactionsAsync_CountsTransactionsWithTheTag()
    {
        var tag = Build();
        await _agent.AddAsync(tag);
        await _transactionAgent.AddAsync(BuildTransaction(tag.Id));
        await _transactionAgent.AddAsync(BuildTransaction(tag.Id));
        await _transactionAgent.AddAsync(BuildTransaction());

        Assert.Equal(2, (await _agent.CountTransactionsAsync(tag.Id)).Value);
    }

    [Fact]
    public async Task FetchTransactionCountsAsync_ReturnsCountPerTag()
    {
        var first  = Build("holiday");
        var second = Build("work");
        await _agent.AddAsync(first);
        await _agent.AddAsync(second);
        await _transactionAgent.AddAsync(BuildTransaction(first.Id, second.Id));
        await _transactionAgent.AddAsync(BuildTransaction(first.Id));

        var counts = (await _agent.FetchTransactionCountsAsync()).Value!;

        Assert.Equal(2, counts[first.Id]);
        Assert.Equal(1, counts[second.Id]);
    }
}
