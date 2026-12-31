using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>The pages of the transactions of an account (#30): newest first, and the order stays the same when the moments are equal.</summary>
public class TransactionRepositoryPagingTests : IDisposable
{
    private readonly SqliteConnection      _connection;
    private readonly AppDbContext          _context;
    private readonly TransactionRepository _repository;
    private readonly Guid                  _accountId = Guid.CreateVersion7();

    public TransactionRepositoryPagingTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionRepository(_context);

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

    private void Add(Guid id, DateTimeOffset date)
    {
        _context.Add(new TransactionEntity
        {
            Id                   = id,
            AccountId            = _accountId,
            Type                 = "Expense",
            Amount               = 1m,
            ConvertedAmount      = 1m,
            CurrencyCode         = "EUR",
            AccountCurrencyCode  = "EUR",
            ExchangeRate         = 1m,
            TransactionDate      = date,
            TransactionDateTicks = date.UtcTicks,
            IsDebit              = true,
            CreatedAt            = date,
            UpdatedAt            = date,
        });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    [Fact]
    public async Task TransactionsOfTheSameMoment_AreInTheOrderOfTheirIds_SoNoRowRepeatsOrIsLostBetweenPages()
    {
        var moment = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var ids    = Enumerable.Range(0, 7).Select(_ => Guid.CreateVersion7()).Order().ToList();
        foreach (var id in ids.AsEnumerable().Reverse())   // stored in the opposite order, so the order of storing cannot give the answer
            Add(id, moment);

        var seen = new List<Guid>();
        for (var skip = 0; skip < 7; skip += 3)
        {
            var page = await _repository.FetchPagedByAccountAsync(_accountId, skip, take: 3);
            Assert.True(page.IsSuccess);
            seen.AddRange(page.Value!.Select(t => t.Id));
        }

        Assert.Equal(ids, seen);
    }

    [Fact]
    public async Task TheNewestComeFirst_AndTheSameMomentDoesNotBreakThat()
    {
        var older = Guid.CreateVersion7();
        var newer = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        Add(older, new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero));
        Add(newer, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        Add(other, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

        var page = await _repository.FetchPagedByAccountAsync(_accountId, 0, 10);

        Assert.Equal(older, page.Value![^1].Id);
        Assert.Equal(new[] { newer, other }.Order().ToArray(), page.Value.Take(2).Select(t => t.Id).ToArray());
    }
}
