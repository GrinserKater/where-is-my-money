using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

public class AccountRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext _context;
    private readonly AccountRepository _repository;

    public AccountRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new AppDbContext(options);
        _context.Database.EnsureCreated();
        _repository = new AccountRepository(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task FetchAllWithDetailsAsync_ReturnsEmpty_WhenNoAccounts()
    {
        var result = await _repository.FetchAllWithDetailsAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task FetchAllWithDetailsAsync_ReturnsAccountsWithCurrencyAndFolder()
    {
        var currency = new CurrencyEntity { Code = "EUR", Name = "Euro", Symbol = "€" };
        var folder = new AccountFolderEntity { Id = Guid.CreateVersion7(), Name = "Cash", SortOrder = 0 };
        var account = new AccountEntity
        {
            Id = Guid.CreateVersion7(), Name = "Wallet",
            CurrencyCode = "EUR", InitialBalance = 50m,
            SortOrder = 0, FolderId = folder.Id
        };
        _context.AddRange(currency, folder, account);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchAllWithDetailsAsync();

        Assert.True(result.IsSuccess);
        var fetched = Assert.Single(result.Value!);
        Assert.Equal("EUR", fetched.Currency!.Code);
        Assert.Equal("Cash", fetched.Folder!.Name);
    }

    [Fact]
    public async Task FetchByIdWithDetailsAsync_ReturnsAccount_WhenExists()
    {
        var currency = new CurrencyEntity { Code = "USD", Name = "Dollar" };
        var account = new AccountEntity
        {
            Id = Guid.CreateVersion7(), Name = "Savings",
            CurrencyCode = "USD", InitialBalance = 1000m, SortOrder = 0
        };
        _context.AddRange(currency, account);
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _repository.FetchByIdWithDetailsAsync(account.Id);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("Savings", result.Value.Name);
        Assert.Equal("USD", result.Value.Currency!.Code);
    }

    [Fact]
    public async Task FetchByIdWithDetailsAsync_ReturnsNull_WhenNotExists()
    {
        var result = await _repository.FetchByIdWithDetailsAsync(Guid.NewGuid());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task AddAsync_PersistsAccount()
    {
        var currency = new CurrencyEntity { Code = "CHF", Name = "Franc", Symbol = "Fr" };
        _context.Add(currency);
        await _context.SaveChangesAsync();

        var account = new AccountEntity
        {
            Id = Guid.CreateVersion7(), Name = "Bank",
            CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 0
        };

        var result = await _repository.AddAsync(account);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await _context.Set<AccountEntity>().CountAsync());
    }

    [Fact]
    public async Task UpdateAsync_UpdatesAccount()
    {
        var currency = new CurrencyEntity { Code = "GBP", Name = "Pound" };
        var account = new AccountEntity
        {
            Id = Guid.CreateVersion7(), Name = "Old Name",
            CurrencyCode = "GBP", InitialBalance = 0m, SortOrder = 0
        };
        _context.AddRange(currency, account);
        await _context.SaveChangesAsync();

        account.Name = "New Name";
        var result = await _repository.UpdateAsync(account);

        Assert.True(result.IsSuccess);
        var updated = await _context.Set<AccountEntity>().FindAsync(account.Id);
        Assert.Equal("New Name", updated!.Name);
    }

    [Fact]
    public async Task DeleteAsync_RemovesAccount()
    {
        var currency = new CurrencyEntity { Code = "JPY", Name = "Yen" };
        var account = new AccountEntity
        {
            Id = Guid.CreateVersion7(), Name = "To Delete",
            CurrencyCode = "JPY", InitialBalance = 0m, SortOrder = 0
        };
        _context.AddRange(currency, account);
        await _context.SaveChangesAsync();

        var result = await _repository.DeleteAsync(account);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, await _context.Set<AccountEntity>().CountAsync());
    }
}
