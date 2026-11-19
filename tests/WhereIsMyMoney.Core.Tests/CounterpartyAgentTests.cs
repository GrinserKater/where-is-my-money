using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

public class CounterpartyAgentTests : IDisposable
{
    private readonly SqliteConnection    _connection;
    private readonly AppDbContext        _context;
    private readonly ICounterpartyAgent  _agent;
    private readonly ITransactionAgent   _transactionAgent;

    private readonly Guid _accountId = Guid.CreateVersion7();

    public CounterpartyAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();

        _transactionAgent = new TransactionAgent(new TransactionRepository(_context));
        _agent            = new CounterpartyAgent(new CounterpartyRepository(_context), _transactionAgent);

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

    private static Counterparty Build(string name = "Shop", CounterpartyKind kind = CounterpartyKind.Payee, bool isArchived = false) => new()
    {
        Id         = Guid.CreateVersion7(),
        Name       = name,
        Kind       = kind,
        IsArchived = isArchived,
    };

    private Transaction BuildTransaction(Guid? counterpartyId = null)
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
            CounterpartyId      = counterpartyId,
            TransactionDate     = date,
            IsDebit             = true,
            CreatedAt           = date,
            UpdatedAt           = date,
        };
    }

    [Fact]
    public async Task FetchAllAsync_ReturnsMappedCounterparties_WithKindAndArchivedFlag()
    {
        await _agent.AddAsync(Build("Shop", CounterpartyKind.Payee));
        await _agent.AddAsync(Build("Employer", CounterpartyKind.Payer, isArchived: true));
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchAllAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        var shop = result.Value.Single(c => c.Name == "Shop");
        Assert.Equal(CounterpartyKind.Payee, shop.Kind);
        Assert.False(shop.IsArchived);
        var employer = result.Value.Single(c => c.Name == "Employer");
        Assert.Equal(CounterpartyKind.Payer, employer.Kind);
        Assert.True(employer.IsArchived);
    }

    [Fact]
    public async Task AddAsync_PersistsKindAsText()
    {
        var counterparty = Build("Employer", CounterpartyKind.Payer);

        var result = await _agent.AddAsync(counterparty);

        Assert.True(result.IsSuccess);
        var entity = await _context.Set<CounterpartyEntity>().SingleAsync();
        Assert.Equal("Payer", entity.Kind);
    }

    [Fact]
    public async Task AddAsync_AllowsTheSameNameInBothLists()
    {
        await _agent.AddAsync(Build("Acme", CounterpartyKind.Payee));

        var result = await _agent.AddAsync(Build("Acme", CounterpartyKind.Payer));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, await _context.Set<CounterpartyEntity>().CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_RenamesCounterparty()
    {
        var counterparty = Build("Shop");
        await _agent.AddAsync(counterparty);
        _context.ChangeTracker.Clear();

        var result = await _agent.UpdateAsync(counterparty with { Name = "Market" });

        Assert.True(result.IsSuccess);
        Assert.Equal("Market", (await _context.Set<CounterpartyEntity>().FindAsync(counterparty.Id))!.Name);
    }

    [Fact]
    public async Task DeleteAsync_DeletesCounterparty_WhenUnused()
    {
        var counterparty = Build();
        await _agent.AddAsync(counterparty);
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(counterparty);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<CounterpartyEntity>().CountAsync());
    }

    [Fact]
    public async Task DeleteAsync_ArchivesCounterparty_WhenUsedByTransactions()
    {
        var counterparty = Build();
        await _agent.AddAsync(counterparty);
        _context.ChangeTracker.Clear();
        await _transactionAgent.AddAsync(BuildTransaction(counterparty.Id));
        await _transactionAgent.AddAsync(BuildTransaction(counterparty.Id));
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(counterparty);

        Assert.True(result.IsSuccess);
        Assert.True((await _context.Set<CounterpartyEntity>().SingleAsync()).IsArchived);
        var transactions = await _context.Set<TransactionEntity>().ToListAsync();
        Assert.Equal(2, transactions.Count);
        Assert.All(transactions, t => Assert.Equal(counterparty.Id, t.CounterpartyId));
    }

    [Fact]
    public async Task ArchiveAsync_SetsFlag_AndUnarchiveAsync_ClearsIt()
    {
        var counterparty = Build();
        await _agent.AddAsync(counterparty);
        _context.ChangeTracker.Clear();

        Assert.True((await _agent.ArchiveAsync(counterparty)).IsSuccess);
        Assert.True((await _context.Set<CounterpartyEntity>().SingleAsync()).IsArchived);

        _context.ChangeTracker.Clear();
        Assert.True((await _agent.UnarchiveAsync(counterparty with { IsArchived = true })).IsSuccess);
        Assert.False((await _context.Set<CounterpartyEntity>().SingleAsync()).IsArchived);
    }

    [Fact]
    public async Task CountTransactionsAsync_ReturnsCountForThatCounterpartyOnly()
    {
        var shop   = Build("Shop");
        var market = Build("Market");
        await _agent.AddAsync(shop);
        await _agent.AddAsync(market);
        _context.ChangeTracker.Clear();
        await _transactionAgent.AddAsync(BuildTransaction(shop.Id));
        await _transactionAgent.AddAsync(BuildTransaction(shop.Id));
        await _transactionAgent.AddAsync(BuildTransaction(market.Id));
        await _transactionAgent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var result = await _agent.CountTransactionsAsync(shop.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value);
    }

    [Fact]
    public async Task FetchTransactionCountsAsync_ReturnsCountsPerCounterparty_IgnoringTransactionsWithout()
    {
        var shop   = Build("Shop");
        var market = Build("Market");
        await _agent.AddAsync(shop);
        await _agent.AddAsync(market);
        _context.ChangeTracker.Clear();
        await _transactionAgent.AddAsync(BuildTransaction(shop.Id));
        await _transactionAgent.AddAsync(BuildTransaction(shop.Id));
        await _transactionAgent.AddAsync(BuildTransaction(market.Id));
        await _transactionAgent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchTransactionCountsAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal(2, result.Value[shop.Id]);
        Assert.Equal(1, result.Value[market.Id]);
    }
}
