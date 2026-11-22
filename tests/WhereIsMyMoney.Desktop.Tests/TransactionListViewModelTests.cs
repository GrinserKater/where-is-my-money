using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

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

    private sealed class FakeCurrencyAgent(IReadOnlyList<Currency> currencies) : ICurrencyAgent
    {
        public Task<Result<IReadOnlyList<Currency>>> FetchAllCurrenciesAsync() =>
            Task.FromResult(Result<IReadOnlyList<Currency>>.Success(currencies));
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

    private TransactionListViewModel CreateVm(
        decimal initialBalance = 0m,
        bool isArchived = false,
        Action<ViewModelBase?>? showOverlay = null,
        Action<decimal>? onDataChanged = null,
        ICurrencyAgent? currencyAgent = null) =>
        new(_accountId, "Main", "EUR", initialBalance, isArchived, _agent, currencyAgent!,
            showOverlay: showOverlay ?? (_ => { }),
            onDataChanged: onDataChanged is null ? null : balance => { onDataChanged(balance); return Task.CompletedTask; });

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

    [Fact]
    public async Task LoadAsync_NonArchivedAccount_SetsDeleteCommandOnRows()
    {
        await _agent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var vm = CreateVm();
        await vm.LoadAsync();

        Assert.All(vm.Transactions, row => Assert.NotNull(row.DeleteCommand));
    }

    [Fact]
    public async Task LoadAsync_ArchivedAccount_DeleteCommandIsNullOnRows()
    {
        await _agent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var vm = CreateVm(isArchived: true);
        await vm.LoadAsync();

        Assert.All(vm.Transactions, row => Assert.Null(row.DeleteCommand));
    }

    [Fact]
    public async Task RequestDeleteTransaction_ShowsConfirmDeleteOverlay()
    {
        await _agent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        ViewModelBase? capturedOverlay = null;
        var vm = CreateVm(showOverlay: v => capturedOverlay = v);
        await vm.LoadAsync();

        vm.Transactions.First().DeleteCommand!.Execute(null);

        Assert.IsType<ConfirmDeleteTransactionViewModel>(capturedOverlay);
    }

    [Fact]
    public async Task RequestDeleteTransaction_CancelCommand_ClosesOverlay()
    {
        await _agent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var overlayHistory = new List<ViewModelBase?>();
        var vm = CreateVm(showOverlay: v => overlayHistory.Add(v));
        await vm.LoadAsync();

        vm.Transactions.First().DeleteCommand!.Execute(null);
        var confirmVm = Assert.IsType<ConfirmDeleteTransactionViewModel>(overlayHistory.Last());
        confirmVm.CancelCommand.Execute(null);

        Assert.Null(overlayHistory.Last());
    }

    [Fact]
    public async Task DeleteTransaction_RemovesTransactionFromList()
    {
        await _agent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        var overlayHistory = new List<ViewModelBase?>();
        var vm = CreateVm(showOverlay: v => overlayHistory.Add(v));
        await vm.LoadAsync();
        Assert.Single(vm.Transactions);

        vm.Transactions.First().DeleteCommand!.Execute(null);
        Assert.IsType<ConfirmDeleteTransactionViewModel>(overlayHistory.Last());
        ((ConfirmDeleteTransactionViewModel)overlayHistory.Last()!).ConfirmCommand.Execute(null);
        await Task.Delay(200);

        Assert.Empty(vm.Transactions);
        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task DeleteTransaction_UpdatesBalance()
    {
        await _agent.AddAsync(BuildTransaction(isDebit: true, amount: 50m));
        _context.ChangeTracker.Clear();

        var overlayHistory = new List<ViewModelBase?>();
        var vm = CreateVm(initialBalance: 1000m, showOverlay: v => overlayHistory.Add(v));
        await vm.LoadAsync();
        Assert.Equal(950m, vm.Balance);

        vm.Transactions.First().DeleteCommand!.Execute(null);
        ((ConfirmDeleteTransactionViewModel)overlayHistory.Last()!).ConfirmCommand.Execute(null);
        await Task.Delay(200);

        Assert.Equal(1000m, vm.Balance);
    }

    [Fact]
    public async Task DeleteTransaction_InvokesOnDataChangedWithNewBalance()
    {
        await _agent.AddAsync(BuildTransaction(isDebit: false, amount: 200m));
        _context.ChangeTracker.Clear();

        decimal? reportedBalance = null;
        var overlayHistory = new List<ViewModelBase?>();
        var vm = CreateVm(initialBalance: 500m,
            showOverlay: v => overlayHistory.Add(v),
            onDataChanged: b => reportedBalance = b);
        await vm.LoadAsync();
        Assert.Equal(700m, vm.Balance);

        vm.Transactions.First().DeleteCommand!.Execute(null);
        ((ConfirmDeleteTransactionViewModel)overlayHistory.Last()!).ConfirmCommand.Execute(null);
        await Task.Delay(200);

        Assert.Equal(500m, reportedBalance);
    }

    [Fact]
    public async Task RequestEditTransaction_ShowsAddEditTransactionOverlay()
    {
        await _agent.AddAsync(BuildTransaction());
        _context.ChangeTracker.Clear();

        ViewModelBase? capturedOverlay = null;
        var vm = CreateVm(
            showOverlay: v => capturedOverlay = v,
            currencyAgent: new FakeCurrencyAgent([new Currency { Code = "EUR", Name = "Euro" }]));
        await vm.LoadAsync();

        vm.Transactions.First().EditCommand!.Execute(null);

        Assert.IsType<AddEditTransactionViewModel>(capturedOverlay);
    }

    [Fact]
    public async Task UndoDelete_AfterDelete_RestoresTransactionAndBalance()
    {
        await _agent.AddAsync(BuildTransaction(isDebit: true, amount: 80m));
        _context.ChangeTracker.Clear();

        var overlayHistory = new List<ViewModelBase?>();
        var vm = CreateVm(initialBalance: 1000m, showOverlay: v => overlayHistory.Add(v));
        await vm.LoadAsync();
        Assert.Equal(920m, vm.Balance);

        vm.Transactions.First().DeleteCommand!.Execute(null);
        ((ConfirmDeleteTransactionViewModel)overlayHistory.Last()!).ConfirmCommand.Execute(null);
        await Task.Delay(200);
        Assert.Empty(vm.Transactions);
        Assert.Equal(1000m, vm.Balance);

        await vm.UndoDeleteCommand.ExecuteAsync(null);

        Assert.Single(vm.Transactions);
        Assert.Equal(920m, vm.Balance);
    }
}
