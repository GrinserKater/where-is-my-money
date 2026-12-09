using System.Collections.Specialized;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Persistence.Entities;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The sums per currency of the sidebar (#69) follow every change of the balances, with a real database.</summary>
public class CurrencyTotalsFlowTests
{
    private static List<(string Code, decimal Amount)> Totals(MainViewModel vm) =>
        vm.CurrencyTotals.Select(t => (t.CurrencyCode, t.Amount)).ToList();

    private static Guid AddAccount(TestDatabase db, string name, string currency, decimal initial, int sort,
        bool hidden = false, bool archived = false)
    {
        if (!db.Context.Currencies.Local.Any(c => c.Code == currency) && !db.Context.Currencies.Any(c => c.Code == currency))
            db.Context.Add(new CurrencyEntity { Code = currency, Name = currency });
        var id = Guid.CreateVersion7();
        db.Context.Add(new AccountEntity
        {
            Id = id, Name = name, CurrencyCode = currency, InitialBalance = initial, SortOrder = sort,
            IsHidden = hidden, IsArchived = archived,
        });
        return id;
    }

    private static async Task<MainViewModel> OpenAsync(TestDatabase db)
    {
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        return vm;
    }

    private static AccountRowViewModel Row(MainViewModel vm, Guid id) =>
        vm.Groups.SelectMany(g => g.Accounts).Concat(vm.HiddenAccounts).Concat(vm.ArchivedAccounts).Single(r => r.Id == id);

    // The two accounts of the test database are in EUR with the balance 0.
    private sealed record Seed(Guid Chf1, Guid Chf2Hidden, Guid Pln, Guid UsdArchived, Guid Eur);

    private static Seed SeedAccounts(TestDatabase db) => new(
        Chf1:        AddAccount(db, "Chf 1", "CHF", 200m, 2),
        Chf2Hidden:  AddAccount(db, "Chf 2", "CHF", -50m, 3, hidden: true),
        Pln:         AddAccount(db, "Pln", "PLN", -1000m, 4),
        UsdArchived: AddAccount(db, "Usd", "USD", 5m, 5, archived: true),
        Eur:         AddAccount(db, "Eur", "EUR", 120m, 6));

    [Fact]
    public async Task TheSums_AreWorkedOutPerCurrency_WhenTheSidebarLoads()
    {
        using var db = new TestDatabase();
        SeedAccounts(db);

        var vm = await OpenAsync(db);

        Assert.Equal([("PLN", -1000m), ("CHF", 150m), ("EUR", 120m)], Totals(vm));   // USD has an archived account only
    }

    [Fact]
    public async Task ATransaction_ChangesTheSumOfItsCurrency()
    {
        using var db = new TestDatabase();
        SeedAccounts(db);
        var vm = await OpenAsync(db);

        await db.AddTransactionAsync();   // an expense of 10 EUR on the first account of the database
        await vm.RefreshAccountBalancesAsync();

        Assert.Equal([("PLN", -1000m), ("CHF", 150m), ("EUR", 110m)], Totals(vm));
    }

    [Fact]
    public async Task HidingAnAccount_KeepsItInTheSum()
    {
        using var db = new TestDatabase();
        var ids = SeedAccounts(db);
        var vm = await OpenAsync(db);

        await vm.HideAccountCommand.ExecuteAsync(Row(vm, ids.Chf1));

        Assert.Equal([("PLN", -1000m), ("CHF", 150m), ("EUR", 120m)], Totals(vm));
    }

    [Fact]
    public async Task ArchivingAnAccount_TakesItOutOfTheSum_AndRestoringPutsItBack()
    {
        using var db = new TestDatabase();
        var ids = SeedAccounts(db);
        var vm = await OpenAsync(db);

        await vm.ArchiveAccountCommand.ExecuteAsync(Row(vm, ids.Chf2Hidden));
        Assert.Equal([("PLN", -1000m), ("CHF", 200m), ("EUR", 120m)], Totals(vm));

        await vm.UnarchiveAccountCommand.ExecuteAsync(Row(vm, ids.Chf2Hidden));
        Assert.Equal([("PLN", -1000m), ("CHF", 150m), ("EUR", 120m)], Totals(vm));
    }

    [Fact]
    public async Task ArchivingTheOnlyAccountOfACurrency_RemovesItsLine()
    {
        using var db = new TestDatabase();
        var ids = SeedAccounts(db);
        var vm = await OpenAsync(db);

        await vm.ArchiveAccountCommand.ExecuteAsync(Row(vm, ids.Pln));

        Assert.Equal([("CHF", 150m), ("EUR", 120m)], Totals(vm));
    }

    [Fact]
    public async Task DeletingAnAccount_ChangesTheSums_AndTheOrder()
    {
        using var db = new TestDatabase();
        var ids = SeedAccounts(db);
        var vm = await OpenAsync(db);

        await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, ids.Pln));
        await Assert.IsType<ConfirmDeleteAccountViewModel>(vm.ActiveOverlay).ConfirmCommand.ExecuteAsync(null);

        Assert.Equal([("CHF", 150m), ("EUR", 120m)], Totals(vm));
    }

    [Fact]
    public async Task WhenNoAccountIsLeft_ThereAreNoLines()
    {
        using var db = new TestDatabase();
        var vm = await OpenAsync(db);
        Assert.Equal([("EUR", 0m)], Totals(vm));

        foreach (var id in new[] { db.AccountId, db.SecondAccountId })
        {
            await vm.DeleteAccountCommand.ExecuteAsync(Row(vm, id));
            await Assert.IsType<ConfirmDeleteAccountViewModel>(vm.ActiveOverlay).ConfirmCommand.ExecuteAsync(null);
        }

        Assert.Empty(vm.CurrencyTotals);
    }

    [Fact]
    public async Task TheList_IsLeftAlone_WhenNothingHasChanged()
    {
        using var db = new TestDatabase();
        SeedAccounts(db);
        var vm = await OpenAsync(db);
        var changes = 0;
        ((INotifyCollectionChanged)vm.CurrencyTotals).CollectionChanged += (_, _) => changes++;

        await vm.RefreshAccountBalancesAsync();
        await vm.LoadAsync();

        Assert.Equal(0, changes);
        Assert.Equal(3, vm.CurrencyTotals.Count);
    }

    [Fact]
    public async Task TheList_IsUpdatedInPlace_WhenASumChanges()
    {
        using var db = new TestDatabase();
        SeedAccounts(db);
        var vm = await OpenAsync(db);
        var changes = 0;
        ((INotifyCollectionChanged)vm.CurrencyTotals).CollectionChanged += (_, _) => changes++;

        await db.AddTransactionAsync();
        await vm.RefreshAccountBalancesAsync();

        Assert.True(changes > 0);
        Assert.Equal(110m, vm.CurrencyTotals.Single(t => t.CurrencyCode == "EUR").Amount);
    }
}
