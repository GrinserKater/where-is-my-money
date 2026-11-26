using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Exceptions;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>An import stores the transactions together with the data created for them, all or nothing.</summary>
public class TransactionImportRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly AppDbContext     _context;
    private readonly TransactionImportRepository _repository;

    private readonly Guid _accountId = Guid.CreateVersion7();

    public TransactionImportRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _repository = new TransactionImportRepository(_context);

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

    private TransactionEntity Tx(Guid? id = null, Guid? categoryId = null, Guid? counterpartyId = null,
                                 IEnumerable<Guid>? tagIds = null, string currency = "EUR")
    {
        var entity = new TransactionEntity
        {
            Id                   = id ?? Guid.CreateVersion7(),
            AccountId            = _accountId,
            Type                 = "Expense",
            Amount               = 10m,
            ConvertedAmount      = 10m,
            CurrencyCode         = currency,
            AccountCurrencyCode  = "EUR",
            ExchangeRate         = 1m,
            TransactionDate      = DateTimeOffset.UtcNow,
            TransactionDateTicks = DateTimeOffset.UtcNow.UtcTicks,
            IsDebit              = true,
            IsImported           = true,
            ImportedAt           = DateTimeOffset.UtcNow,
            CategoryId           = categoryId,
            CounterpartyId       = counterpartyId,
            CreatedAt            = DateTimeOffset.UtcNow,
            UpdatedAt            = DateTimeOffset.UtcNow,
        };
        entity.TransactionTags = (tagIds ?? []).Select(t => new TransactionTagEntity { TransactionId = entity.Id, TagId = t }).ToList();
        return entity;
    }

    private (int Categories, int Counterparties, int Tags, int Transactions, int Links) Counts()
    {
        _context.ChangeTracker.Clear();
        return (_context.Categories.Count(), _context.Counterparties.Count(), _context.Tags.Count(),
                _context.Transactions.Count(), _context.TransactionTags.Count());
    }

    [Fact]
    public async Task SaveAsync_StoresEverythingTogether()
    {
        var parent       = new CategoryEntity     { Id = Guid.CreateVersion7(), Name = "Travel" };
        var child        = new CategoryEntity     { Id = Guid.CreateVersion7(), Name = "Hotels", ParentId = parent.Id };
        var counterparty = new CounterpartyEntity { Id = Guid.CreateVersion7(), Name = "Hotel", Kind = "Payee" };
        var tag          = new TagEntity          { Id = Guid.CreateVersion7(), Name = "trip" };
        var first        = Tx(categoryId: child.Id, counterpartyId: counterparty.Id, tagIds: [tag.Id]);
        var second       = Tx();

        var result = await _repository.SaveAsync([parent, child], [counterparty], [tag], [first, second]);

        Assert.True(result.IsSuccess);
        Assert.Equal((2, 1, 1, 2, 1), Counts());
        var stored = _context.Transactions.Include(t => t.TransactionTags).Single(t => t.Id == first.Id);
        Assert.Equal(child.Id, stored.CategoryId);
        Assert.Equal(counterparty.Id, stored.CounterpartyId);
        Assert.Equal([tag.Id], stored.TransactionTags.Select(l => l.TagId));
        Assert.True(stored.IsImported);
        Assert.NotNull(stored.ImportedAt);
        Assert.Equal(parent.Id, _context.Categories.Single(c => c.Id == child.Id).ParentId);
    }

    [Fact]
    public async Task SaveAsync_StoresASubcategory_GivenBeforeItsParent()
    {
        var parent = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Travel" };
        var child  = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Hotels", ParentId = parent.Id };

        var result = await _repository.SaveAsync([child, parent], [], [], [Tx(categoryId: child.Id)]);

        Assert.True(result.IsSuccess);
        Assert.Equal((2, 0, 0, 1, 0), Counts());
    }

    [Fact]
    public async Task SaveAsync_WithNothingToStore_Succeeds()
    {
        var result = await _repository.SaveAsync([], [], [], []);

        Assert.True(result.IsSuccess);
        Assert.Equal((0, 0, 0, 0, 0), Counts());
    }

    [Fact]
    public async Task SaveAsync_StoresNothing_WhenATransactionIsAlreadyThere()
    {
        var existing = Tx();
        await _repository.SaveAsync([], [], [], [existing]);
        var before = Counts();

        var result = await _repository.SaveAsync(
            [new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Ghost" }],
            [new CounterpartyEntity { Id = Guid.CreateVersion7(), Name = "Ghost", Kind = "Payee" }],
            [new TagEntity { Id = Guid.CreateVersion7(), Name = "ghost" }],
            [Tx(), Tx(id: existing.Id)]);

        Assert.False(result.IsSuccess);
        var error = Assert.IsType<PersistenceException>(result.Error);
        Assert.NotNull(error.InnerException);
        Assert.Equal(before, Counts());
        Assert.Empty(_context.Categories);
        Assert.Empty(_context.Tags);
    }

    [Fact]
    public async Task SaveAsync_StoresNothing_WhenATransactionHasAnUnknownCurrency()
    {
        var result = await _repository.SaveAsync(
            [new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Ghost" }],
            [],
            [new TagEntity { Id = Guid.CreateVersion7(), Name = "ghost" }],
            [Tx(), Tx(currency: "XXX")]);

        Assert.False(result.IsSuccess);
        Assert.Equal((0, 0, 0, 0, 0), Counts());
    }

    [Fact]
    public async Task SaveAsync_CanBeUsedAgain_AfterAFailure()
    {
        var broken = await _repository.SaveAsync([], [], [], [Tx(currency: "XXX")]);
        Assert.False(broken.IsSuccess);

        var fine = await _repository.SaveAsync(
            [new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Fun" }], [], [], [Tx()]);

        Assert.True(fine.IsSuccess);
        Assert.Equal((1, 0, 0, 1, 0), Counts());
    }

    [Fact]
    public async Task AfterAFailure_TheOtherRepositoriesOfTheContext_StillWork()
    {
        var broken = await _repository.SaveAsync([], [], [], [Tx(currency: "XXX")]);
        Assert.False(broken.IsSuccess);

        // What the failed import tried to store must not be left in the context to fail the next save.
        var added = await new TransactionRepository(_context).AddAsync(Tx());

        Assert.True(added.IsSuccess);
        Assert.Equal((0, 0, 0, 1, 0), Counts());
    }

    [Fact]
    public async Task SaveAsync_DoesNotSave_TheChangesOfOtherEntitiesTheContextIsTracking()
    {
        var account = _context.Accounts.Single(a => a.Id == _accountId);
        account.Name = "Renamed behind the back";

        var result = await _repository.SaveAsync([], [], [], [Tx()]);

        Assert.True(result.IsSuccess);
        _context.ChangeTracker.Clear();
        Assert.Equal("Main", _context.Accounts.Single(a => a.Id == _accountId).Name);
    }
}
