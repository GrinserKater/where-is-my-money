using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

public class TransactionListViewModelTests : IDisposable
{
    private readonly SqliteConnection  _connection;
    private readonly AppDbContext      _context;
    private readonly ITransactionAgent _agent;

    private readonly Guid _accountId = Guid.CreateVersion7();

    public TransactionListViewModelTests()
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
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Transaction BuildTransaction(bool isDebit = false, decimal amount = 100m) => new()
    {
        Id                  = Guid.CreateVersion7(),
        AccountId           = _accountId,
        Type                = isDebit ? TransactionType.Expense : TransactionType.Income,
        Amount              = amount,
        ConvertedAmount     = amount,
        Currency            = new Currency { Code = "EUR", Name = "Euro" },
        AccountCurrencyCode = "EUR",
        ExchangeRate        = 1m,
        IsDebit             = isDebit,
        TransactionDate     = DateTimeOffset.UtcNow,
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    private TransactionListViewModel CreateVm(decimal initialBalance = 0m, bool isArchived = false) =>
        new(_accountId, "Main", "EUR", initialBalance, isArchived, _agent, null!, showOverlay: _ => { });

    [Fact]
    public async Task LoadAsync_SetsIsEmpty_WhenNoTransactions()
    {
        var vm = CreateVm(initialBalance: 500m);

        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.Equal(500m, vm.Balance);
    }

    [Fact]
    public async Task LoadAsync_PopulatesTransactions_AndClearsIsEmpty()
    {
        await _agent.AddAsync(BuildTransaction(isDebit: false));
        await _agent.AddAsync(BuildTransaction(isDebit: true));
        _context.ChangeTracker.Clear();

        var vm = CreateVm();
        await vm.LoadAsync();

        Assert.False(vm.IsEmpty);
        Assert.Equal(2, vm.Transactions.Count);
    }

    [Fact]
    public async Task LoadAsync_ComputesBalance()
    {
        await _agent.AddAsync(BuildTransaction(isDebit: false, amount: 300m));
        await _agent.AddAsync(BuildTransaction(isDebit: true,  amount: 100m));
        _context.ChangeTracker.Clear();

        var vm = CreateVm(initialBalance: 1000m);
        await vm.LoadAsync();

        Assert.Equal(1200m, vm.Balance);
    }

    [Fact]
    public void IsReadOnly_ReflectsIsArchived()
    {
        Assert.True(CreateVm(isArchived: true).IsReadOnly);
        Assert.False(CreateVm(isArchived: false).IsReadOnly);
    }
}
