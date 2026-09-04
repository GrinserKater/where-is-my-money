using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

public class AccountAgentTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly IAccountAgent _agent;

    public AccountAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _agent = new AccountAgent(new AccountRepository(_context));
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private async Task SeedCurrency(string code = "EUR", string name = "Euro")
    {
        _context.Add(new CurrencyEntity { Code = code, Name = name });
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private Account BuildAccount(string currencyCode = "EUR") => new()
    {
        Id = Guid.CreateVersion7(),
        Name = "Test Account",
        Currency = new Currency { Code = currencyCode, Name = "Euro" },
        InitialBalance = 100m,
        SortOrder = 0
    };

    [Fact]
    public async Task FetchAllAccountsAsync_ReturnsEmpty_WhenNoAccounts()
    {
        var result = await _agent.FetchAllAccountsAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchAllAccountsAsync_ReturnsMappedAccounts()
    {
        await SeedCurrency();
        await _agent.AddAccountAsync(BuildAccount());
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchAllAccountsAsync();

        Assert.True(result.IsSuccess);
        var account = Assert.Single(result.Value!);
        Assert.Equal("Test Account", account.Name);
        Assert.Equal("EUR", account.Currency.Code);
    }

    [Fact]
    public async Task FetchAccountByIdAsync_ReturnsAccount_WhenExists()
    {
        await SeedCurrency();
        var model = BuildAccount();
        await _agent.AddAccountAsync(model);
        _context.ChangeTracker.Clear();

        var result = await _agent.FetchAccountByIdAsync(model.Id);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(model.Id, result.Value.Id);
    }

    [Fact]
    public async Task FetchAccountByIdAsync_ReturnsNull_WhenNotExists()
    {
        var result = await _agent.FetchAccountByIdAsync(Guid.NewGuid());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task AddAccountAsync_PersistsAccount()
    {
        await SeedCurrency();

        var result = await _agent.AddAccountAsync(BuildAccount());

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await _context.Set<AccountEntity>().CountAsync());
    }

    [Fact]
    public async Task UpdateAccountAsync_UpdatesAccount()
    {
        await SeedCurrency();
        var model = BuildAccount();
        await _agent.AddAccountAsync(model);
        _context.ChangeTracker.Clear();

        var updated = model with { Name = "Updated Name" };
        var result = await _agent.UpdateAccountAsync(updated);

        Assert.True(result.IsSuccess);
        var entity = await _context.Set<AccountEntity>().FindAsync(model.Id);
        Assert.Equal("Updated Name", entity!.Name);
    }

    [Fact]
    public async Task DeleteAccountAsync_RemovesAccount()
    {
        await SeedCurrency();
        var model = BuildAccount();
        await _agent.AddAccountAsync(model);
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAccountAsync(model);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<AccountEntity>().CountAsync());
    }
}
