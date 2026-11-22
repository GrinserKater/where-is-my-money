using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Persistence;
using WhereIsMyMoney.Persistence.Entities;
using WhereIsMyMoney.Core.Mapping;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>A transfer is two linked Transfer transactions: a debit on the source account, a credit on the target.</summary>
public class TransactionTransferTests : IDisposable
{
    private readonly SqliteConnection  _connection;
    private readonly AppDbContext      _context;
    private readonly ITransactionAgent _agent;

    private readonly Guid _eurAccount = Guid.CreateVersion7();
    private readonly Guid _chfAccount = Guid.CreateVersion7();
    private readonly Guid _eurAccount2 = Guid.CreateVersion7();

    public TransactionTransferTests()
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
            new CurrencyEntity { Code = "EUR", Name = "Euro",  Symbol = "€" },
            new CurrencyEntity { Code = "CHF", Name = "Franc", Symbol = "Fr" },
            new AccountEntity  { Id = _eurAccount,  Name = "Main",    CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 0 },
            new AccountEntity  { Id = _chfAccount,  Name = "Swiss",   CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 1 },
            new AccountEntity  { Id = _eurAccount2, Name = "Savings", CurrencyCode = "EUR", InitialBalance = 0m, SortOrder = 2 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };
    private static readonly Currency Chf = new() { Code = "CHF", Name = "Franc" };

    /// <summary>The debit leg: leaves the source account (EUR) and is worth <paramref name="debited"/> there.</summary>
    private Transaction Debit(decimal amount = 100m, decimal debited = 100m, Currency? currency = null, Guid? accountId = null, string accountCurrency = "EUR") => new()
    {
        Id                  = Guid.CreateVersion7(),
        AccountId           = accountId ?? _eurAccount,
        Type                = TransactionType.Transfer,
        Amount              = amount,
        ConvertedAmount     = debited,
        Currency            = currency ?? Eur,
        AccountCurrencyCode = accountCurrency,
        ExchangeRate        = debited / amount,
        TransactionDate     = new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero),
        IsDebit             = true,
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    /// <summary>The credit leg: arrives on the target account in its own currency.</summary>
    private Transaction Credit(decimal amount = 100m, Currency? currency = null, Guid? accountId = null, string accountCurrency = "EUR") => new()
    {
        Id                  = Guid.CreateVersion7(),
        AccountId           = accountId ?? _eurAccount2,
        Type                = TransactionType.Transfer,
        Amount              = amount,
        ConvertedAmount     = amount,
        Currency            = currency ?? Eur,
        AccountCurrencyCode = accountCurrency,
        ExchangeRate        = 1m,
        TransactionDate     = new DateTimeOffset(2026, 11, 20, 10, 30, 0, TimeSpan.Zero),
        IsDebit             = false,
        CreatedAt           = DateTimeOffset.UtcNow,
        UpdatedAt           = DateTimeOffset.UtcNow,
    };

    private Task<int> CountAsync() => _context.Set<TransactionEntity>().AsNoTracking().CountAsync();

    private async Task<(Transaction Debit, Transaction Credit)> StoreAsync(Transaction? debit = null, Transaction? credit = null)
    {
        debit  ??= Debit();
        credit ??= Credit();
        Assert.True((await _agent.AddTransferAsync(debit, credit)).IsSuccess);
        _context.ChangeTracker.Clear();
        return (debit with { LinkedTransactionId = credit.Id }, credit with { LinkedTransactionId = debit.Id });
    }

    [Fact]
    public async Task AddTransferAsync_StoresTwoLegs_LinkedToEachOther_EvenWhenTheCallerSetNoLinks()
    {
        var debit  = Debit();
        var credit = Credit();

        var result = await _agent.AddTransferAsync(debit, credit);
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        var storedDebit  = (await _agent.FetchByIdAsync(debit.Id)).Value!;
        var storedCredit = (await _agent.FetchByIdAsync(credit.Id)).Value!;
        Assert.Equal(credit.Id, storedDebit.LinkedTransactionId);
        Assert.Equal(debit.Id,  storedCredit.LinkedTransactionId);
        Assert.True(storedDebit.IsDebit);
        Assert.False(storedCredit.IsDebit);
        Assert.Equal(_eurAccount,  storedDebit.AccountId);
        Assert.Equal(_eurAccount2, storedCredit.AccountId);
        Assert.All(new[] { storedDebit, storedCredit }, t => Assert.Equal(TransactionType.Transfer, t.Type));
    }

    [Fact]
    public async Task AddTransferAsync_KeepsTheAmountsOfBothLegs_BetweenCurrencies()
    {
        // 100 CHF arrive on the Swiss account, 108 EUR leave the main account (rate: EUR per 1 CHF).
        var debit  = Debit(amount: 100m, debited: 108m, currency: Chf);
        var credit = Credit(amount: 100m, currency: Chf, accountId: _chfAccount, accountCurrency: "CHF");

        await _agent.AddTransferAsync(debit, credit);
        _context.ChangeTracker.Clear();

        var storedDebit  = (await _agent.FetchByIdAsync(debit.Id)).Value!;
        var storedCredit = (await _agent.FetchByIdAsync(credit.Id)).Value!;
        Assert.Equal((100m, 108m, 1.08m, "CHF"), (storedDebit.Amount, storedDebit.ConvertedAmount, storedDebit.ExchangeRate, storedDebit.Currency.Code));
        Assert.Equal((100m, 100m, 1m, "CHF"), (storedCredit.Amount, storedCredit.ConvertedAmount, storedCredit.ExchangeRate, storedCredit.Currency.Code));
    }

    [Fact]
    public async Task AddTransferAsync_StoresNothing_WhenTheSecondLegCannotBeSaved()
    {
        var result = await _agent.AddTransferAsync(Debit(), Credit(accountId: Guid.CreateVersion7()));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task AddTransferAsync_RejectsInvalidPairs_AndStoresNothing()
    {
        var cases = new (string Reason, Transaction Debit, Transaction Credit, string Message)[]
        {
            ("same account",  Debit(), Credit(accountId: _eurAccount),
                "A transfer needs two different accounts."),
            ("two debits",    Debit(), Credit() with { IsDebit = true },
                "A transfer needs a debit leg and a credit leg of type Transfer."),
            ("two credits",   Debit() with { IsDebit = false }, Credit(),
                "A transfer needs a debit leg and a credit leg of type Transfer."),
            ("wrong type",    Debit() with { Type = TransactionType.Expense }, Credit(),
                "A transfer needs a debit leg and a credit leg of type Transfer."),
            ("zero amount",   Debit(), Credit(amount: 0m),
                "A transfer amount must be positive."),
            ("negative debit", Debit() with { ConvertedAmount = -1m }, Credit(),
                "A transfer amount must be positive."),
            ("with category", Debit() with { CategoryId = Guid.CreateVersion7() }, Credit(),
                "A transfer cannot have a category, a payee or payer, or tags."),
            ("with payee",    Debit(), Credit() with { CounterpartyId = Guid.CreateVersion7() },
                "A transfer cannot have a category, a payee or payer, or tags."),
            ("with tags",     Debit() with { TagIds = [Guid.CreateVersion7()] }, Credit(),
                "A transfer cannot have a category, a payee or payer, or tags."),
        };

        foreach (var (reason, debit, credit, message) in cases)
        {
            var result = await _agent.AddTransferAsync(debit, credit);

            Assert.False(result.IsSuccess, reason);
            Assert.IsType<InvalidOperationException>(result.Error);
            Assert.Equal(message, result.Error!.Message);
        }
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task AddAsync_And_UpdateAsync_RejectASingleTransferLeg()
    {
        var leg = Debit();

        var add    = await _agent.AddAsync(leg);
        var update = await _agent.UpdateAsync(leg);

        Assert.False(add.IsSuccess);
        Assert.False(update.IsSuccess);
        Assert.Equal("A transfer must be saved together with its other leg.", add.Error!.Message);
        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task UpdateTransferAsync_ChangesBothLegs_AndMarksThemEdited()
    {
        var (debit, credit) = await StoreAsync();

        var result = await _agent.UpdateTransferAsync(
            debit  with { Amount = 40m, ConvertedAmount = 40m, Description = "rent" },
            credit with { Amount = 40m, ConvertedAmount = 40m, Description = "rent" });
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        foreach (var id in new[] { debit.Id, credit.Id })
        {
            var stored = (await _agent.FetchByIdAsync(id)).Value!;
            Assert.Equal(40m, stored.Amount);
            Assert.Equal("rent", stored.Description);
            Assert.True(stored.IsEdited);
        }
    }

    [Fact]
    public async Task UpdateTransferAsync_KeepsTheLinks_EvenWhenTheCallerPassesNone()
    {
        var (debit, credit) = await StoreAsync();

        var result = await _agent.UpdateTransferAsync(
            debit  with { LinkedTransactionId = null, Description = "a" },
            credit with { LinkedTransactionId = null, Description = "a" });
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        Assert.Equal(credit.Id, (await _agent.FetchByIdAsync(debit.Id)).Value!.LinkedTransactionId);
        Assert.Equal(debit.Id,  (await _agent.FetchByIdAsync(credit.Id)).Value!.LinkedTransactionId);
    }

    [Fact]
    public async Task UpdateAsync_RejectsAStoredTransferLeg_AndChangesNothing()
    {
        var (debit, _) = await StoreAsync();

        var result = await _agent.UpdateAsync(debit with { Amount = 1m, ConvertedAmount = 1m });
        _context.ChangeTracker.Clear();

        Assert.False(result.IsSuccess);
        Assert.Equal("A transfer must be saved together with its other leg.", result.Error!.Message);
        Assert.Equal(100m, (await _agent.FetchByIdAsync(debit.Id)).Value!.Amount);
    }

    [Fact]
    public async Task UpdateTransferAsync_MovesTheLegsToOtherAccounts_AndSwappingThemSwapsTheDirections()
    {
        var (debit, credit) = await StoreAsync();

        // Money now goes the other way: the former target is the new source.
        var newDebit  = credit with { IsDebit = true };
        var newCredit = debit  with { IsDebit = false };
        var result = await _agent.UpdateTransferAsync(newDebit, newCredit);
        _context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        var first  = (await _agent.FetchByIdAsync(credit.Id)).Value!;
        var second = (await _agent.FetchByIdAsync(debit.Id)).Value!;
        Assert.True(first.IsDebit);
        Assert.Equal(_eurAccount2, first.AccountId);
        Assert.False(second.IsDebit);
        Assert.Equal(_eurAccount, second.AccountId);
    }

    [Fact]
    public async Task UpdateTransferAsync_ChangesNothing_WhenOneLegCannotBeSaved()
    {
        var (debit, credit) = await StoreAsync();

        var result = await _agent.UpdateTransferAsync(
            debit  with { Amount = 5m, ConvertedAmount = 5m },
            credit with { Amount = 5m, ConvertedAmount = 5m, AccountId = Guid.CreateVersion7() });
        _context.ChangeTracker.Clear();

        Assert.False(result.IsSuccess);
        Assert.Equal(100m, (await _agent.FetchByIdAsync(debit.Id)).Value!.Amount);
        Assert.Equal(_eurAccount2, (await _agent.FetchByIdAsync(credit.Id)).Value!.AccountId);
    }

    [Fact]
    public async Task UpdateTransferAsync_RejectsInvalidPairs()
    {
        var (debit, credit) = await StoreAsync();

        var result = await _agent.UpdateTransferAsync(debit, credit with { AccountId = debit.AccountId });

        Assert.False(result.IsSuccess);
        Assert.Equal("A transfer needs two different accounts.", result.Error!.Message);
    }

    [Fact]
    public async Task DeleteAsync_OfEitherLeg_RemovesBothLegs()
    {
        foreach (var deleteDebit in new[] { true, false })
        {
            var (debit, credit) = await StoreAsync();

            var result = await _agent.DeleteAsync(deleteDebit ? debit : credit);

            Assert.True(result.IsSuccess);
            Assert.Equal(0, await CountAsync());
        }
    }

    [Fact]
    public async Task DeleteAsync_OfALegWhoseOtherLegIsMissing_RemovesOnlyThatLeg()
    {
        var orphan = Debit() with { LinkedTransactionId = Guid.CreateVersion7() };
        var other  = Credit();
        // Stored directly: a leg whose partner is gone (e.g. data from before transfers were saved as a pair).
        _context.AddRange((orphan).ToEntity(), other.ToEntity());
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var result = await _agent.DeleteAsync(orphan);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task DeleteAsync_OfAPlainTransaction_DoesNotTouchTransferLegs()
    {
        await StoreAsync();
        var plain = Debit() with { Type = TransactionType.Expense, IsDebit = true, AccountId = _chfAccount, AccountCurrencyCode = "CHF" };
        await _agent.AddAsync(plain);
        _context.ChangeTracker.Clear();

        await _agent.DeleteAsync(plain);

        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task AccountBalances_FollowTheLegs_BetweenCurrencies()
    {
        var debit  = Debit(amount: 100m, debited: 108m, currency: Chf);
        var credit = Credit(amount: 100m, currency: Chf, accountId: _chfAccount, accountCurrency: "CHF");
        await _agent.AddTransferAsync(debit, credit);

        var sums = (await _agent.FetchTransactionSumsByAccountAsync()).Value!;

        Assert.Equal(-108m, sums[_eurAccount]);
        Assert.Equal(100m,  sums[_chfAccount]);
    }

    [Fact]
    public async Task TheOtherLegCanBeFetchedThroughTheLink()
    {
        var (debit, credit) = await StoreAsync();

        var fetched = (await _agent.FetchByIdAsync(debit.LinkedTransactionId!.Value)).Value!;

        Assert.Equal(credit.Id, fetched.Id);
        Assert.Equal(debit.Id, fetched.LinkedTransactionId);
        Assert.Equal("EUR", fetched.Currency.Code);
    }

    [Fact]
    public async Task FetchAccountIdsAsync_ReturnsTheAccountOfEachTransaction_AndSkipsUnknownIds()
    {
        var (debit, credit) = await StoreAsync();
        var unknown = Guid.CreateVersion7();

        var result = await _agent.FetchAccountIdsAsync([debit.Id, credit.Id, unknown]);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal(_eurAccount,  result.Value![debit.Id]);
        Assert.Equal(_eurAccount2, result.Value![credit.Id]);
        Assert.False(result.Value!.ContainsKey(unknown));
    }

    [Fact]
    public async Task FetchAccountIdsAsync_WithNoIds_ReturnsAnEmptyMap()
    {
        await StoreAsync();

        var result = await _agent.FetchAccountIdsAsync([]);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }
}
