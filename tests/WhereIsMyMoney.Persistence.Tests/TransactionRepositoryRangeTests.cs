using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>Operations on several transactions at once are all-or-nothing (used for the two legs of a transfer).</summary>
public class TransactionRepositoryRangeTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _accountId      = Guid.CreateVersion7();
    private readonly Guid _otherAccountId = Guid.CreateVersion7();

    public TransactionRepositoryRangeTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context    = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

        _context.AddRange(
            new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" },
            new AccountEntity  { Id = _accountId,      Name = "Main",  CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity  { Id = _otherAccountId, Name = "Other", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 1 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private TransactionEntity Build(Guid? accountId = null, string type = "Transfer", bool isDebit = false, decimal amount = 100m)
    {
        var date = DateTimeOffset.UtcNow;
        return new()
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = accountId ?? _accountId,
            Type                 = type,
            Amount               = amount,
            ConvertedAmount      = amount,
            CurrencyCode         = "EUR",
            AccountCurrencyCode  = "EUR",
            ExchangeRate         = 1m,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = isDebit,
            CreatedAt            = date,
            UpdatedAt            = date,
        };
    }

    private Task<int> CountAsync() => _context.Set<TransactionEntity>().AsNoTracking().CountAsync();

    [Fact]
    public async Task AddRangeAsync_StoresAllEntities()
    {
        var result = await _repository.AddRangeAsync([Build(isDebit: true), Build(_otherAccountId)]);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task AddRangeAsync_StoresNothing_WhenOneEntityIsInvalid()
    {
        var result = await _repository.AddRangeAsync([Build(isDebit: true), Build(_otherAccountId, type: "Stranger")]);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task AddRangeAsync_StoresNothing_WhenOneEntityPointsToAMissingAccount()
    {
        var result = await _repository.AddRangeAsync([Build(isDebit: true), Build(Guid.CreateVersion7())]);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task AddRangeAsync_CanBeUsedAgain_AfterAFailure()
    {
        await _repository.AddRangeAsync([Build(isDebit: true), Build(_otherAccountId, type: "Stranger")]);

        var retry = await _repository.AddRangeAsync([Build(isDebit: true), Build(_otherAccountId)]);

        Assert.True(retry.IsSuccess);
        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task UpdateRangeAsync_UpdatesAllEntities()
    {
        var first  = Build(isDebit: true);
        var second = Build(_otherAccountId);
        await _repository.AddRangeAsync([first, second]);

        first.Amount  = first.ConvertedAmount  = 7m;
        second.Amount = second.ConvertedAmount = 9m;
        var result = await _repository.UpdateRangeAsync([first, second]);
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        Assert.Equal(7m, (await _context.Set<TransactionEntity>().FindAsync(first.Id))!.Amount);
        Assert.Equal(9m, (await _context.Set<TransactionEntity>().FindAsync(second.Id))!.Amount);
    }

    [Fact]
    public async Task UpdateRangeAsync_ChangesNothing_WhenOneEntityIsInvalid()
    {
        var first  = Build(isDebit: true);
        var second = Build(_otherAccountId);
        await _repository.AddRangeAsync([first, second]);

        first.Amount = first.ConvertedAmount = 7m;
        second.AccountId = Guid.CreateVersion7();
        var result = await _repository.UpdateRangeAsync([first, second]);
        _context.ChangeTracker.Clear();

        Assert.False(result.IsSuccess);
        Assert.Equal(100m, (await _context.Set<TransactionEntity>().FindAsync(first.Id))!.Amount);
        Assert.Equal(_otherAccountId, (await _context.Set<TransactionEntity>().FindAsync(second.Id))!.AccountId);
    }

    [Fact]
    public async Task DeleteRangeAsync_RemovesAllEntities_AndLeavesOthers()
    {
        var first  = Build(isDebit: true);
        var second = Build(_otherAccountId);
        var other  = Build(type: "Income");
        await _repository.AddRangeAsync([first, second, other]);

        var result = await _repository.DeleteRangeAsync([first, second]);

        Assert.True(result.IsSuccess);
        Assert.Equal(other.Id, (await _context.Set<TransactionEntity>().AsNoTracking().SingleAsync()).Id);
    }
}
