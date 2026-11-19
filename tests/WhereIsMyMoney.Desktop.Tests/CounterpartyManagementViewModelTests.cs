using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

public class CounterpartyManagementViewModelTests : IDisposable
{
    private readonly SqliteConnection   _connection;
    private readonly AppDbContext       _context;
    private readonly ICounterpartyAgent _agent;
    private readonly ITransactionAgent  _transactionAgent;

    private readonly Guid _accountId = Guid.CreateVersion7();

    public CounterpartyManagementViewModelTests()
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

    private CounterpartyManagementViewModel CreateVm(CounterpartyKind kind = CounterpartyKind.Payee) =>
        new(_agent, kind, () => { });

    private async Task<Counterparty> AddAsync(string name, CounterpartyKind kind = CounterpartyKind.Payee, bool isArchived = false)
    {
        var item   = new Counterparty { Id = Guid.CreateVersion7(), Name = name, Kind = kind, IsArchived = isArchived };
        var result = await _agent.AddAsync(item);
        Assert.True(result.IsSuccess);
        _context.ChangeTracker.Clear();
        return item;
    }

    private async Task AddTransactionAsync(Guid counterpartyId)
    {
        var date   = DateTimeOffset.UtcNow;
        var result = await _transactionAgent.AddAsync(new Transaction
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
        });
        Assert.True(result.IsSuccess);
        _context.ChangeTracker.Clear();
    }

    private static ArchivableRowViewModel Row(CounterpartyManagementViewModel vm, string name) =>
        vm.Items.Single(r => r.Name == name);

    private static Task Run(ICommand? command) => ((IAsyncRelayCommand)command!).ExecuteAsync(null);

    private async Task<CounterpartyEntity> ReloadAsync(Guid id)
    {
        _context.ChangeTracker.Clear();
        return await _context.Set<CounterpartyEntity>().SingleAsync(c => c.Id == id);
    }

    [Theory]
    [InlineData(CounterpartyKind.Payee, "Payees")]
    [InlineData(CounterpartyKind.Payer, "Payers")]
    public void Title_DependsOnKind(CounterpartyKind kind, string expected) =>
        Assert.Equal(expected, CreateVm(kind).Title);

    [Fact]
    public async Task LoadAsync_ShowsOnlyItemsOfThisKind_SortedByName()
    {
        await AddAsync("Shop", CounterpartyKind.Payee);
        await AddAsync("Bakery", CounterpartyKind.Payee);
        await AddAsync("Employer", CounterpartyKind.Payer);
        var vm = CreateVm(CounterpartyKind.Payee);

        await vm.LoadAsync();

        Assert.Equal(["Bakery", "Shop"], vm.Items.Select(r => r.Name));
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task LoadAsync_IsEmpty_WhenThereAreNoItemsOfThisKind()
    {
        await AddAsync("Employer", CounterpartyKind.Payer);
        var vm = CreateVm(CounterpartyKind.Payee);

        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task LoadAsync_ArchivesOnDelete_IsTrueOnlyForItemsUsedByTransactions()
    {
        var used = await AddAsync("Shop");
        await AddAsync("Bakery");
        await AddTransactionAsync(used.Id);
        var vm = CreateVm();

        await vm.LoadAsync();

        Assert.True(Row(vm, "Shop").ArchivesOnDelete);
        Assert.False(Row(vm, "Bakery").ArchivesOnDelete);
    }

    [Fact]
    public async Task ConfirmAdd_AddsAnItemOfThisKind()
    {
        var vm = CreateVm(CounterpartyKind.Payer);
        await vm.LoadAsync();
        vm.StartAddCommand.Execute(null);
        vm.NewName = "  Employer  ";

        await vm.ConfirmAddCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
        Assert.False(vm.IsAdding);
        Assert.Equal(["Employer"], vm.Items.Select(r => r.Name));
        var stored = await _context.Set<CounterpartyEntity>().SingleAsync();
        Assert.Equal("Payer", stored.Kind);
    }

    [Fact]
    public async Task ConfirmAddCommand_IsDisabled_ForBlankName()
    {
        var vm = CreateVm();

        vm.NewName = "   ";

        Assert.False(vm.ConfirmAddCommand.CanExecute(null));
    }

    [Fact]
    public async Task ConfirmAdd_Fails_WhenNameExistsInThisList_IgnoringCase()
    {
        await AddAsync("Shop");
        var vm = CreateVm();
        await vm.LoadAsync();
        vm.NewName = "shop";

        await vm.ConfirmAddCommand.ExecuteAsync(null);

        Assert.Equal("A payee with this name already exists.", vm.Error);
        Assert.Equal(1, await _context.Set<CounterpartyEntity>().CountAsync());
    }

    [Fact]
    public async Task ConfirmAdd_Fails_WhenNameExistsAsArchivedItem()
    {
        await AddAsync("Shop", isArchived: true);
        var vm = CreateVm();
        await vm.LoadAsync();
        vm.NewName = "Shop";

        await vm.ConfirmAddCommand.ExecuteAsync(null);

        Assert.Equal("A payee with this name already exists.", vm.Error);
    }

    [Fact]
    public async Task ConfirmAdd_AllowsTheSameNameInTheOtherList()
    {
        await AddAsync("Acme", CounterpartyKind.Payee);
        var vm = CreateVm(CounterpartyKind.Payer);
        await vm.LoadAsync();
        vm.NewName = "Acme";

        await vm.ConfirmAddCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
        Assert.Equal(2, await _context.Set<CounterpartyEntity>().CountAsync());
    }

    [Fact]
    public async Task CancelAdd_ResetsTheForm()
    {
        var vm = CreateVm();
        vm.StartAddCommand.Execute(null);
        vm.NewName = "Draft";

        vm.CancelAddCommand.Execute(null);

        Assert.False(vm.IsAdding);
        Assert.Equal(string.Empty, vm.NewName);
    }

    [Fact]
    public async Task ConfirmEdit_RenamesTheItem()
    {
        var shop = await AddAsync("Shop");
        var vm   = CreateVm();
        await vm.LoadAsync();
        var row = Row(vm, "Shop");
        row.StartEditCommand!.Execute(null);
        row.PendingName = "Market";

        await Run(row.ConfirmEditCommand);

        Assert.Null(vm.Error);
        Assert.Equal("Market", (await ReloadAsync(shop.Id)).Name);
    }

    [Fact]
    public async Task ConfirmEdit_Fails_WhenNameExistsInThisList()
    {
        var shop = await AddAsync("Shop");
        await AddAsync("Market");
        var vm = CreateVm();
        await vm.LoadAsync();
        var row = Row(vm, "Shop");
        row.StartEditCommand!.Execute(null);
        row.PendingName = "market";

        await Run(row.ConfirmEditCommand);

        Assert.Equal("A payee with this name already exists.", vm.Error);
        Assert.Equal("Shop", (await ReloadAsync(shop.Id)).Name);
    }

    [Fact]
    public async Task ConfirmEdit_KeepingTheSameName_IsNotADuplicate()
    {
        var shop = await AddAsync("Shop");
        var vm   = CreateVm();
        await vm.LoadAsync();
        var row = Row(vm, "Shop");
        row.StartEditCommand!.Execute(null);
        row.PendingName = "SHOP";

        await Run(row.ConfirmEditCommand);

        Assert.Null(vm.Error);
        Assert.Equal("SHOP", (await ReloadAsync(shop.Id)).Name);
    }

    [Fact]
    public async Task ConfirmEdit_WithBlankName_CancelsTheEdit()
    {
        await AddAsync("Shop");
        var vm = CreateVm();
        await vm.LoadAsync();
        var row = Row(vm, "Shop");
        row.StartEditCommand!.Execute(null);
        row.PendingName = "  ";

        await Run(row.ConfirmEditCommand);

        Assert.False(row.IsEditing);
        Assert.Equal("Shop", row.Name);
    }

    [Fact]
    public async Task Delete_ArchivesTheItem_WhenUsedByTransactions()
    {
        var shop = await AddAsync("Shop");
        await AddTransactionAsync(shop.Id);
        var vm = CreateVm();
        await vm.LoadAsync();

        await Run(Row(vm, "Shop").DeleteCommand);

        Assert.Null(vm.Error);
        Assert.True(Row(vm, "Shop").IsArchived);
        Assert.True((await ReloadAsync(shop.Id)).IsArchived);
    }

    [Fact]
    public async Task Delete_RemovesTheItem_WhenUnused()
    {
        await AddAsync("Shop");
        var vm = CreateVm();
        await vm.LoadAsync();

        await Run(Row(vm, "Shop").DeleteCommand);

        Assert.Null(vm.Error);
        Assert.Empty(vm.Items);
        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task Unarchive_ClearsTheArchivedFlag()
    {
        var old = await AddAsync("Old shop", isArchived: true);
        var vm  = CreateVm();
        await vm.LoadAsync();

        await Run(Row(vm, "Old shop").UnarchiveCommand);

        Assert.Null(vm.Error);
        Assert.False(Row(vm, "Old shop").IsArchived);
        Assert.False((await ReloadAsync(old.Id)).IsArchived);
    }
}
