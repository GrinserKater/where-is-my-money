using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// Deleting an account: what a deletion would delete, and the deletion of the account together with the other legs of its transfers
/// (the legs in other accounts that link to a leg of the account and are linked back by it) in one save.
/// </summary>
public class AccountDeletionRepositoryTests : IDisposable
{
    private readonly SqliteConnection    _connection;
    private readonly AppDbContext        _context;
    private readonly AccountRepository   _accounts;
    private readonly TransactionRepository _transactions;

    private readonly Guid _a = Guid.CreateVersion7();   // "Alpha": the account that is deleted
    private readonly Guid _b = Guid.CreateVersion7();   // "bravo"
    private readonly Guid _c = Guid.CreateVersion7();   // "Charlie"

    public AccountDeletionRepositoryTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _accounts     = new AccountRepository(_context);
        _transactions = new TransactionRepository(_context);

        _context.Add(new CurrencyEntity { Code = "EUR", Name = "Euro" });
        _context.AddRange(
            new AccountEntity { Id = _a, Name = "Alpha",   CurrencyCode = "EUR", SortOrder = 0 },
            new AccountEntity { Id = _b, Name = "bravo",   CurrencyCode = "EUR", SortOrder = 1 },
            new AccountEntity { Id = _c, Name = "Charlie", CurrencyCode = "EUR", SortOrder = 2 });
        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private TransactionEntity Tx(Guid account, string type = "Expense", bool isDebit = true, decimal amount = 10m, Guid? linked = null, Guid? id = null)
    {
        var date = new DateTimeOffset(2026, 3, 14, 10, 0, 0, TimeSpan.Zero);
        var entity = new TransactionEntity
        {
            Id = id ?? Guid.CreateVersion7(), AccountId = account, Type = type, Amount = amount, ConvertedAmount = amount,
            CurrencyCode = "EUR", AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = isDebit,
            TransactionDate = date, TransactionDateTicks = date.UtcTicks, CreatedAt = date, UpdatedAt = date,
            LinkedTransactionId = linked,
        };
        _context.Add(entity);
        return entity;
    }

    /// <summary>A transfer: two legs linked to each other (the debit one leaves <paramref name="from"/>).</summary>
    private (Guid Out, Guid In) Transfer(Guid from, Guid to, decimal amount = 10m)
    {
        var outId = Guid.CreateVersion7();
        var inId  = Guid.CreateVersion7();
        Tx(from, "Transfer", isDebit: true,  amount, linked: inId,  id: outId);
        Tx(to,   "Transfer", isDebit: false, amount, linked: outId, id: inId);
        return (outId, inId);
    }

    private void Save()
    {
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    private int Count(Guid? account = null)
    {
        _context.ChangeTracker.Clear();
        return account is { } id ? _context.Transactions.Count(t => t.AccountId == id) : _context.Transactions.Count();
    }

    private async Task<AccountDeletionImpact> Impact(Guid account)
    {
        var result = await _accounts.FetchDeletionImpactAsync(account);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private Task<Result> Delete() =>
        _accounts.DeleteWithTransferPartnersAsync(new AccountEntity { Id = _a, Name = "Alpha", CurrencyCode = "EUR" });

    // ── What a deletion would delete ────────────────────────────────────────────────────

    [Fact]
    public async Task TheDescription_CountsAllTheTransactionsOfTheAccount_TheLegsOfTransfersToo()
    {
        Tx(_a); Tx(_a, "Income", isDebit: false);
        Transfer(_a, _b);
        Tx(_b);   // of another account
        Save();

        var impact = await Impact(_a);

        Assert.Equal(3, impact.TransactionCount);
    }

    [Fact]
    public async Task TheDescription_ListsTheAccountsOfTheOtherLegs_WithTheNumberOfLegsInEach()
    {
        Transfer(_a, _b); Transfer(_a, _b); Transfer(_c, _a);
        Save();

        var impact = await Impact(_a);

        Assert.Equal(
            [(_b, "bravo", 2), (_c, "Charlie", 1)],
            impact.OtherLegs.OrderBy(l => l.AccountName, StringComparer.OrdinalIgnoreCase).Select(l => (l.AccountId, l.AccountName, l.Legs)));
    }

    [Fact]
    public async Task TheDescription_DoesNotCountTransfersBetweenOtherAccounts()
    {
        Transfer(_b, _c);
        Tx(_a);
        Save();

        var impact = await Impact(_a);

        Assert.Equal(1, impact.TransactionCount);
        Assert.Empty(impact.OtherLegs);
    }

    [Fact]
    public async Task TheDescription_IgnoresLegsWithoutAPartner()
    {
        Tx(_a, "Transfer", linked: Guid.CreateVersion7());   // the other leg was deleted
        Tx(_a, "Transfer", linked: null);                    // a transfer leg that links to nothing
        Save();

        var impact = await Impact(_a);

        Assert.Equal(2, impact.TransactionCount);   // they are transactions of the account, and go with it
        Assert.Empty(impact.OtherLegs);
    }

    [Fact]
    public async Task TheDescription_IgnoresALinkThatIsNotMutual()
    {
        var stranger = Tx(_c, "Transfer", isDebit: false);
        var theirsId = Guid.CreateVersion7();
        Tx(_a, "Transfer", linked: theirsId);                                           // mine points to theirs...
        Tx(_b, "Transfer", isDebit: false, linked: stranger.Id, id: theirsId);          // ...theirs points to a leg of another account
        Save();

        var impact = await Impact(_a);

        Assert.Empty(impact.OtherLegs);
    }

    [Fact]
    public async Task TheDescription_IgnoresATransactionThatIsNotATransferLeg_EvenWithALink()
    {
        var partner = Guid.CreateVersion7();
        var mine    = Guid.CreateVersion7();
        Tx(_a, "Expense", linked: partner, id: mine);                                   // an expense with a link to a leg that links back
        Tx(_b, "Transfer", isDebit: false, linked: mine, id: partner);
        Save();

        var impact = await Impact(_a);

        Assert.Empty(impact.OtherLegs);
    }

    [Fact]
    public async Task TheDescription_IgnoresAPartnerThatIsNotATransferLeg()
    {
        var partner = Guid.CreateVersion7();
        var mine    = Guid.CreateVersion7();
        Tx(_a, "Transfer", linked: partner, id: mine);
        Tx(_b, "Expense", linked: mine, id: partner);   // a link that is broken: this is an ordinary expense
        Save();

        var impact = await Impact(_a);

        Assert.Empty(impact.OtherLegs);
    }

    [Fact]
    public async Task TheDescription_IgnoresALegWhosePartnerIsInTheSameAccount()
    {
        Transfer(_a, _a);
        Save();

        var impact = await Impact(_a);

        Assert.Equal(2, impact.TransactionCount);
        Assert.Empty(impact.OtherLegs);
    }

    [Fact]
    public async Task TheDescription_OfAnAccountWithoutTransactions_IsZero()
    {
        Tx(_b);
        Save();

        var impact = await Impact(_a);

        Assert.Equal(0, impact.TransactionCount);
        Assert.Empty(impact.OtherLegs);
    }

    [Fact]
    public async Task TheDescription_OfAnAccountThatDoesNotExist_IsNothing()
    {
        var result = await _accounts.FetchDeletionImpactAsync(Guid.CreateVersion7());

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    // ── The deletion ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Delete_RemovesTheAccount_ItsTransactions_AndTheOtherLegsOfItsTransfers()
    {
        Tx(_a); Tx(_a, "Income", isDebit: false);
        Transfer(_a, _b); Transfer(_c, _a); Transfer(_a, _c);
        Tx(_b);
        Save();

        var result = await Delete();

        Assert.True(result.IsSuccess, result.Error?.Message);
        _context.ChangeTracker.Clear();
        Assert.DoesNotContain(_context.Accounts, a => a.Id == _a);
        Assert.Equal(0, Count(_a));
        Assert.Equal(1, Count(_b));   // only its own expense is left
        Assert.Equal(0, Count(_c));   // its three transfers were all with the deleted account
    }

    [Fact]
    public async Task Delete_KeepsEverythingElse()
    {
        var category     = new CategoryEntity { Id = Guid.CreateVersion7(), Name = "Food" };
        var counterparty = new CounterpartyEntity { Id = Guid.CreateVersion7(), Name = "Shop", Kind = "Payee" };
        var tag          = new TagEntity { Id = Guid.CreateVersion7(), Name = "home" };
        _context.AddRange(category, counterparty, tag);
        var own = Tx(_b);
        own.CategoryId = category.Id;
        own.CounterpartyId = counterparty.Id;
        own.TransactionTags = [new TransactionTagEntity { TransactionId = own.Id, TagId = tag.Id }];
        Transfer(_b, _c);          // between other accounts
        Transfer(_a, _b);          // the one that goes
        Save();

        var result = await Delete();

        Assert.True(result.IsSuccess, result.Error?.Message);
        _context.ChangeTracker.Clear();
        Assert.Equal(2, _context.Accounts.Count());
        Assert.Equal(3, Count());   // the expense of B and the two legs of the transfer between B and C
        Assert.Single(_context.Categories);
        Assert.Single(_context.Counterparties);
        Assert.Single(_context.Tags);
        Assert.Single(_context.Set<TransactionTagEntity>());
    }

    [Fact]
    public async Task Delete_ChangesTheBalancesOfTheOtherAccounts_ByTheLegsThatWereDeleted()
    {
        Tx(_b, isDebit: false, amount: 100m);   // +100
        Transfer(_a, _b, 30m);                  // B gets +30
        Transfer(_b, _a, 5m);                   // B loses 5
        Save();
        var before = (await _transactions.FetchTransactionSumsByAccountAsync()).Value!;
        Assert.Equal(125m, before[_b]);

        await Delete();

        var after = (await _transactions.FetchTransactionSumsByAccountAsync()).Value!;
        Assert.Equal(100m, after[_b]);
        Assert.False(after.ContainsKey(_a));
    }

    [Fact]
    public async Task Delete_OfAnAccountWithLegsThatLinkToNothing_Succeeds()
    {
        Tx(_a, "Transfer", linked: Guid.CreateVersion7());
        Tx(_b);
        Save();

        var result = await Delete();

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(1, Count());
    }

    [Fact]
    public async Task Delete_DoesNotTouchALegOfAnotherAccountThatOnlyPointsToALegOfTheAccount()
    {
        var mine  = Tx(_a, "Transfer", linked: Guid.CreateVersion7());     // mine links elsewhere
        var other = Tx(_b, "Transfer", isDebit: false, linked: mine.Id);   // theirs points to mine, mine does not point back
        Save();

        await Delete();

        Assert.Equal(1, Count(_b));
        _context.ChangeTracker.Clear();
        Assert.Equal(other.Id, _context.Transactions.Single(t => t.AccountId == _b).Id);
    }

    [Fact]
    public async Task Delete_NeverDeletesAnOrdinaryTransactionOfAnotherAccount_EvenWhenALinkIsBroken()
    {
        var partner = Guid.CreateVersion7();
        var mine    = Guid.CreateVersion7();
        Tx(_a, "Transfer", linked: partner, id: mine);
        Tx(_b, "Expense", linked: mine, id: partner);
        Save();

        await Delete();

        Assert.Equal(1, Count(_b));
    }

    [Fact]
    public async Task AfterAFailedDeletion_AnotherRepositoryOfTheContext_DoesNotTryToDeleteAgain()
    {
        Transfer(_a, _b);
        Save();
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "CREATE TRIGGER RefuseToDeleteAnAccount BEFORE DELETE ON Accounts BEGIN SELECT RAISE(ABORT, 'refused'); END";
            command.ExecuteNonQuery();
        }
        Assert.False((await Delete()).IsSuccess);   // the trigger is still there

        var date   = new DateTimeOffset(2026, 3, 15, 10, 0, 0, TimeSpan.Zero);
        var result = await _transactions.AddAsync(new TransactionEntity
        {
            Id = Guid.CreateVersion7(), AccountId = _c, Type = "Expense", Amount = 1m, ConvertedAmount = 1m, CurrencyCode = "EUR",
            AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true, TransactionDate = date, TransactionDateTicks = date.UtcTicks,
            CreatedAt = date, UpdatedAt = date,
        });

        Assert.True(result.IsSuccess, result.Error?.Message);   // the refused deletion is not tried again with it
    }

    [Fact]
    public async Task Delete_OfAnAccountWithoutTransactions_RemovesOnlyTheAccount()
    {
        Tx(_b);
        Save();

        var result = await Delete();

        Assert.True(result.IsSuccess, result.Error?.Message);
        _context.ChangeTracker.Clear();
        Assert.Equal(2, _context.Accounts.Count());
        Assert.Equal(1, Count());
    }

    [Fact]
    public async Task Delete_Works_WhenTheContextTracksTheAccountAlready()
    {
        Transfer(_a, _b);
        Save();
        await _context.Accounts.FindAsync(_a);   // the application keeps the context: the account is tracked

        var result = await Delete();

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(0, Count());
    }

    [Fact]
    public async Task Delete_DeletesNothing_WhenTheAccountCannotBeDeleted()
    {
        Transfer(_a, _b); Transfer(_c, _a);
        Save();
        using (var command = _connection.CreateCommand())
        {
            // the database refuses to delete the account, after the other legs were removed in the same save
            command.CommandText = "CREATE TRIGGER RefuseToDeleteAnAccount BEFORE DELETE ON Accounts BEGIN SELECT RAISE(ABORT, 'refused'); END";
            command.ExecuteNonQuery();
        }

        var result = await Delete();

        Assert.False(result.IsSuccess);
        _context.ChangeTracker.Clear();
        Assert.Equal(3, _context.Accounts.Count());
        Assert.Equal(1, Count(_b));   // the other legs are still there
        Assert.Equal(1, Count(_c));
        Assert.Equal(2, Count(_a));
    }

    [Fact]
    public async Task AfterAFailedDeletion_TheRepositoryCanDeleteAgain()
    {
        Transfer(_a, _b);
        Save();
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "CREATE TRIGGER RefuseToDeleteAnAccount BEFORE DELETE ON Accounts BEGIN SELECT RAISE(ABORT, 'refused'); END";
            command.ExecuteNonQuery();
        }
        Assert.False((await Delete()).IsSuccess);
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "DROP TRIGGER RefuseToDeleteAnAccount";
            command.ExecuteNonQuery();
        }

        var result = await Delete();

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(0, Count());
    }
}
