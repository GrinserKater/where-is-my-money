using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

public class CounterpartyRepositoryTests : IDisposable
{
    private readonly SqliteConnection       _connection;
    private readonly AppDbContext           _context;
    private readonly CounterpartyRepository _repository;

    public CounterpartyRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context    = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _repository = new CounterpartyRepository(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static CounterpartyEntity Build(string name = "Shop", string kind = "Payee", bool isArchived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        Kind       = kind,
        IsArchived = isArchived,
    };

    [Fact]
    public async Task AddAsync_And_FetchAllAsync_RoundTripKindAndArchivedFlag()
    {
        await _repository.AddAsync(Build("Shop", "Payee"));
        await _repository.AddAsync(Build("Employer", "Payer", isArchived: true));
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchAllAsync();

        Assert.True(result.IsSuccess);
        var employer = result.Value!.Single(c => c.Name == "Employer");
        Assert.Equal("Payer", employer.Kind);
        Assert.True(employer.IsArchived);
        Assert.False(result.Value!.Single(c => c.Name == "Shop").IsArchived);
    }

    [Fact]
    public async Task AddAsync_Fails_WhenKindIsInvalid()
    {
        var result = await _repository.AddAsync(Build(kind: "Stranger"));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, await _context.Set<CounterpartyEntity>().CountAsync());
    }

    [Fact]
    public async Task DeleteAsync_Fails_WhenTransactionReferences_FkRestrict()
    {
        var currency     = new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" };
        var accountId    = Guid.CreateVersion7();
        var account      = new AccountEntity { Id = accountId, Name = "Main", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 };
        var counterparty = Build();
        _context.AddRange(currency, account, counterparty);
        await _context.SaveChangesAsync();

        var txDate = DateTimeOffset.UtcNow;
        _context.Add(new TransactionEntity
        {
            Id                   = Guid.CreateVersion7(),
            AccountId            = accountId,
            Type                 = "Expense",
            Amount               = 10m,
            ConvertedAmount      = 10m,
            CurrencyCode         = "EUR",
            AccountCurrencyCode  = "EUR",
            ExchangeRate         = 1m,
            CounterpartyId       = counterparty.Id,
            TransactionDate      = txDate,
            TransactionDateTicks = txDate.UtcTicks,
            IsDebit              = true,
            CreatedAt            = DateTimeOffset.UtcNow,
            UpdatedAt            = DateTimeOffset.UtcNow,
        });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.DeleteAsync(counterparty);

        Assert.False(result.IsSuccess);
        Assert.Equal(1, await _context.Set<CounterpartyEntity>().CountAsync());
    }
}
