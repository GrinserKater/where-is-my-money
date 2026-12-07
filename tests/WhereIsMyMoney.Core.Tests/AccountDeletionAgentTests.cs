using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>What deleting an account would delete, and the deletion with the other legs of its transfers, through the agent.</summary>
public class AccountDeletionAgentTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;
    private readonly IAccountAgent    _agent;
    private readonly ITransactionAgent _transactions;

    private readonly Guid _alpha   = Guid.CreateVersion7();
    private readonly Guid _bravo   = Guid.CreateVersion7();
    private readonly Guid _charlie = Guid.CreateVersion7();

    public AccountDeletionAgentTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _agent        = new AccountAgent(new AccountRepository(_context));
        _transactions = new TransactionAgent(new TransactionRepository(_context));

        _context.Add(new CurrencyEntity { Code = "EUR", Name = "Euro" });
        _context.AddRange(
            new AccountEntity { Id = _alpha,   Name = "Alpha",   CurrencyCode = "EUR", SortOrder = 0 },
            new AccountEntity { Id = _bravo,   Name = "bravo",   CurrencyCode = "EUR", SortOrder = 1 },
            new AccountEntity { Id = _charlie, Name = "Charlie", CurrencyCode = "EUR", SortOrder = 2 });
        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private void Leg(Guid account, bool isDebit, decimal amount, Guid id, Guid linked)
    {
        var date = new DateTimeOffset(2026, 3, 14, 10, 0, 0, TimeSpan.Zero);
        _context.Add(new TransactionEntity
        {
            Id = id, AccountId = account, Type = "Transfer", Amount = amount, ConvertedAmount = amount, CurrencyCode = "EUR",
            AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = isDebit, TransactionDate = date,
            TransactionDateTicks = date.UtcTicks, CreatedAt = date, UpdatedAt = date, LinkedTransactionId = linked,
        });
    }

    private void Transfer(Guid from, Guid to, decimal amount)
    {
        var outId = Guid.CreateVersion7();
        var inId  = Guid.CreateVersion7();
        Leg(from, true, amount, outId, inId);
        Leg(to, false, amount, inId, outId);
    }

    private void Expense(Guid account, decimal amount)
    {
        var date = new DateTimeOffset(2026, 3, 14, 10, 0, 0, TimeSpan.Zero);
        _context.Add(new TransactionEntity
        {
            Id = Guid.CreateVersion7(), AccountId = account, Type = "Expense", Amount = amount, ConvertedAmount = amount,
            CurrencyCode = "EUR", AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true, TransactionDate = date,
            TransactionDateTicks = date.UtcTicks, CreatedAt = date, UpdatedAt = date,
        });
    }

    private async Task<Account> Alpha()
    {
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return (await _agent.FetchAccountByIdAsync(_alpha)).Value!;
    }

    [Fact]
    public async Task TheDescription_SaysHowManyTransactionsThereAre_AndWhereTheOtherLegsOfTheTransfersAre()
    {
        Expense(_alpha, 1m);
        Transfer(_alpha, _bravo, 10m);
        Transfer(_charlie, _alpha, 20m);
        Transfer(_alpha, _charlie, 30m);
        await Alpha();

        var result = await _agent.DescribeDeletionAsync(_alpha);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var info = result.Value!;
        Assert.Equal(4, info.TransactionCount);
        Assert.Equal(3, info.TransferCount);
        Assert.Equal([(_bravo, "bravo", 1), (_charlie, "Charlie", 2)], info.OtherAccounts.Select(a => (a.AccountId, a.AccountName, a.Legs)));
    }

    [Fact]
    public async Task TheAccountsOfTheOtherLegs_AreInTheOrderOfTheirNames_IgnoringTheCase()
    {
        Transfer(_alpha, _charlie, 1m);
        Transfer(_alpha, _bravo, 1m);
        await Alpha();

        var info = (await _agent.DescribeDeletionAsync(_alpha)).Value!;

        Assert.Equal(["bravo", "Charlie"], info.OtherAccounts.Select(a => a.AccountName));
    }

    [Fact]
    public async Task TheAccountsOfTheOtherLegs_AreInTheOrderOfTheirNames_NotOfTheirIds()
    {
        var zulu = new Guid("00000000-0000-0000-0000-000000000001");   // the smaller id, the later name
        var mike = new Guid("00000000-0000-0000-0000-000000000002");
        _context.AddRange(
            new AccountEntity { Id = zulu, Name = "zulu", CurrencyCode = "EUR", SortOrder = 3 },
            new AccountEntity { Id = mike, Name = "Mike", CurrencyCode = "EUR", SortOrder = 4 });
        Transfer(_alpha, zulu, 1m);
        Transfer(_alpha, mike, 1m);
        await Alpha();

        var info = (await _agent.DescribeDeletionAsync(_alpha)).Value!;

        Assert.Equal(["Mike", "zulu"], info.OtherAccounts.Select(a => a.AccountName));
    }

    [Fact]
    public async Task TheDescription_FailsWithTheErrorOfTheDatabase_WhenItCannotBeRead()
    {
        await Alpha();
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "DROP TABLE Transactions";
            command.ExecuteNonQuery();
        }

        var result = await _agent.DescribeDeletionAsync(_alpha);

        Assert.False(result.IsSuccess);
        Assert.NotEqual("The account was not found.", result.Error!.Message);
    }

    [Fact]
    public async Task AnAccountWithoutTransfers_HasNoTransfersInTheDescription()
    {
        Expense(_alpha, 1m);
        await Alpha();

        var info = (await _agent.DescribeDeletionAsync(_alpha)).Value!;

        Assert.Equal((1, 0), (info.TransactionCount, info.TransferCount));
        Assert.Empty(info.OtherAccounts);
    }

    [Fact]
    public async Task AnAccountWithoutTransactions_HasNothingInTheDescription()
    {
        var info = (await _agent.DescribeDeletionAsync(_alpha)).Value!;

        Assert.Equal((0, 0), (info.TransactionCount, info.TransferCount));
    }

    [Fact]
    public async Task TheDescription_OfAnAccountThatDoesNotExist_IsAFailureWithAMessage()
    {
        var result = await _agent.DescribeDeletionAsync(Guid.CreateVersion7());

        Assert.False(result.IsSuccess);
        Assert.Equal("The account was not found.", result.Error!.Message);
    }

    [Fact]
    public async Task Delete_RemovesTheOtherLegs_AndChangesTheBalancesOfTheOtherAccounts()
    {
        Expense(_bravo, 7m);                 // bravo: -7
        Transfer(_alpha, _bravo, 30m);       // bravo: +30
        Transfer(_bravo, _alpha, 5m);        // bravo: -5
        var alpha = await Alpha();
        var before = (await _transactions.FetchTransactionSumsByAccountAsync()).Value!;
        Assert.Equal(18m, before[_bravo]);

        var result = await _agent.DeleteAccountAsync(alpha);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var after = (await _transactions.FetchTransactionSumsByAccountAsync()).Value!;
        Assert.Equal(-7m, after[_bravo]);
        _context.ChangeTracker.Clear();
        Assert.Equal(2, _context.Accounts.Count());
        Assert.Equal(1, _context.Transactions.Count());   // the expense of bravo
    }

    [Fact]
    public async Task Delete_OfAnAccountWithoutTransfers_StillDeletesTheAccountAndItsTransactions()
    {
        Expense(_alpha, 1m);
        Expense(_bravo, 2m);
        var alpha = await Alpha();

        var result = await _agent.DeleteAccountAsync(alpha);

        Assert.True(result.IsSuccess, result.Error?.Message);
        _context.ChangeTracker.Clear();
        Assert.DoesNotContain(_context.Accounts, a => a.Id == _alpha);
        Assert.Equal(1, _context.Transactions.Count());
    }
}
