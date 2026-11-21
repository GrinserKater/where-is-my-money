using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

public class TransactionTagRepositoryTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;

    private readonly Guid _accountId = Guid.CreateVersion7();
    private readonly TagEntity _holiday = new() { Id = Guid.CreateVersion7(), Name = "holiday" };
    private readonly TagEntity _work    = new() { Id = Guid.CreateVersion7(), Name = "work" };
    private readonly TagEntity _gift    = new() { Id = Guid.CreateVersion7(), Name = "gift" };

    public TransactionTagRepositoryTests()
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
            new AccountEntity  { Id = _accountId, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            _holiday, _work, _gift);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private TransactionEntity Build(params TagEntity[] tags)
    {
        var date = DateTimeOffset.UtcNow;
        var id   = Guid.CreateVersion7();
        return new()
        {
            Id                   = id,
            AccountId            = _accountId,
            Type                 = "Expense",
            Amount               = 10m,
            ConvertedAmount      = 10m,
            CurrencyCode         = "EUR",
            AccountCurrencyCode  = "EUR",
            ExchangeRate         = 1m,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = true,
            CreatedAt            = date,
            UpdatedAt            = date,
            TransactionTags      = tags.Select(t => new TransactionTagEntity { TransactionId = id, TagId = t.Id }).ToList(),
        };
    }

    private static TransactionEntity WithTags(TransactionEntity source, params TagEntity[] tags) => new()
    {
        Id                   = source.Id,
        AccountId            = source.AccountId,
        Type                 = source.Type,
        Amount               = source.Amount,
        ConvertedAmount      = source.ConvertedAmount,
        CurrencyCode         = source.CurrencyCode,
        AccountCurrencyCode  = source.AccountCurrencyCode,
        ExchangeRate         = source.ExchangeRate,
        TransactionDate      = source.TransactionDate,
        TransactionDateTicks = source.TransactionDateTicks,
        IsDebit              = source.IsDebit,
        CreatedAt            = source.CreatedAt,
        UpdatedAt            = source.UpdatedAt,
        TransactionTags      = tags.Select(t => new TransactionTagEntity { TransactionId = source.Id, TagId = t.Id }).ToList(),
    };

    private async Task<List<Guid>> StoredTagIdsAsync(Guid transactionId) =>
        await _context.Set<TransactionTagEntity>().AsNoTracking()
            .Where(l => l.TransactionId == transactionId).Select(l => l.TagId).ToListAsync();

    [Fact]
    public async Task AddAsync_StoresTheTagLinks()
    {
        var tx = Build(_holiday, _work);

        var result = await _repository.AddAsync(tx);

        Assert.True(result.IsSuccess);
        Assert.Equivalent(new[] { _holiday.Id, _work.Id }, await StoredTagIdsAsync(tx.Id));
    }

    [Fact]
    public async Task FetchByAccountAsync_FetchPagedAndFetchById_IncludeTheTagLinks()
    {
        var tx = Build(_holiday, _gift);
        await _repository.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var all   = await _repository.FetchByAccountAsync(_accountId);
        var paged = await _repository.FetchPagedByAccountAsync(_accountId, 0, 10);
        var one   = await _repository.FetchByIdWithCurrencyAsync(tx.Id);

        var expected = new[] { _holiday.Id, _gift.Id };
        Assert.Equivalent(expected, all.Value!.Single().TransactionTags.Select(l => l.TagId));
        Assert.Equivalent(expected, paged.Value!.Single().TransactionTags.Select(l => l.TagId));
        Assert.Equivalent(expected, one.Value!.TransactionTags.Select(l => l.TagId));
    }

    [Fact]
    public async Task UpdateAsync_ReplacesTheSetOfTags_AddingAndRemoving()
    {
        var tx = Build(_holiday, _work);
        await _repository.AddAsync(tx);

        var result = await _repository.UpdateAsync(WithTags(tx, _work, _gift));

        Assert.True(result.IsSuccess);
        Assert.Equivalent(new[] { _work.Id, _gift.Id }, await StoredTagIdsAsync(tx.Id));
    }

    [Fact]
    public async Task UpdateAsync_WithNoTags_RemovesAllTagLinks()
    {
        var tx = Build(_holiday, _work);
        await _repository.AddAsync(tx);

        var result = await _repository.UpdateAsync(WithTags(tx));

        Assert.True(result.IsSuccess);
        Assert.Empty(await StoredTagIdsAsync(tx.Id));
    }

    [Fact]
    public async Task UpdateAsync_WithUnchangedTags_KeepsThem_AndStillUpdatesTheTransaction()
    {
        var tx = Build(_holiday);
        await _repository.AddAsync(tx);
        var updated = WithTags(tx, _holiday);
        updated.Amount = 99m;

        var result = await _repository.UpdateAsync(updated);
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        Assert.Equal([_holiday.Id], await StoredTagIdsAsync(tx.Id));
        Assert.Equal(99m, (await _context.Set<TransactionEntity>().SingleAsync()).Amount);
    }

    [Fact]
    public async Task UpdateAsync_DoesNotTouchTheTagLinksOfOtherTransactions()
    {
        var first  = Build(_holiday);
        var second = Build(_work);
        await _repository.AddAsync(first);
        await _repository.AddAsync(second);

        await _repository.UpdateAsync(WithTags(first, _gift));

        Assert.Equal([_work.Id], await StoredTagIdsAsync(second.Id));
    }

    [Fact]
    public async Task UpdateAsync_LeavesTheCallersEntityWithItsTags()
    {
        var tx = Build(_holiday, _work);
        await _repository.AddAsync(tx);
        var updated = WithTags(tx, _gift);

        await _repository.UpdateAsync(updated);

        Assert.Equal([_gift.Id], updated.TransactionTags.Select(l => l.TagId));
    }

    [Fact]
    public async Task DeleteAsync_OfATransaction_RemovesItsTagLinks_ButNotTheTags()
    {
        var tx = Build(_holiday, _work);
        await _repository.AddAsync(tx);

        var result = await _repository.DeleteAsync(tx);

        Assert.True(result.IsSuccess);
        Assert.Empty(await _context.Set<TransactionTagEntity>().ToListAsync());
        Assert.Equal(3, await _context.Set<TagEntity>().CountAsync());
    }

    [Fact]
    public async Task DeletingATagUsedByATransaction_Fails_FkRestrict()
    {
        var tx = Build(_holiday);
        await _repository.AddAsync(tx);
        _context.ChangeTracker.Clear();

        var result = await new TagRepository(_context).DeleteAsync(_holiday);

        Assert.False(result.IsSuccess);
        Assert.Equal(3, await _context.Set<TagEntity>().CountAsync());
    }

    [Fact]
    public async Task CountByTagAsync_CountsTheTransactionsUsingTheTag()
    {
        await _repository.AddAsync(Build(_holiday, _work));
        await _repository.AddAsync(Build(_holiday));
        await _repository.AddAsync(Build());

        Assert.Equal(2, (await _repository.CountByTagAsync(_holiday.Id)).Value);
        Assert.Equal(1, (await _repository.CountByTagAsync(_work.Id)).Value);
        Assert.Equal(0, (await _repository.CountByTagAsync(_gift.Id)).Value);
    }

    [Fact]
    public async Task FetchCountsByTagAsync_ReturnsCountPerUsedTag()
    {
        await _repository.AddAsync(Build(_holiday, _work));
        await _repository.AddAsync(Build(_holiday));

        var result = await _repository.FetchCountsByTagAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value![_holiday.Id]);
        Assert.Equal(1, result.Value![_work.Id]);
        Assert.False(result.Value!.ContainsKey(_gift.Id));
    }

    [Fact]
    public async Task FetchCountsByTagAsync_ReturnsEmpty_WhenNoTransactionHasTags()
    {
        await _repository.AddAsync(Build());

        var result = await _repository.FetchCountsByTagAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }
}
