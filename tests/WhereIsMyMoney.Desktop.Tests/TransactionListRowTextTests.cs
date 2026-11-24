using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The category and the counterparty on the transaction list, with the real agents and the real view.</summary>
public class TransactionListRowTextTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction Tx(TestDatabase db, string? description, Guid? categoryId = null, Guid? counterpartyId = null, string? note = null) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = db.AccountId, Type = TransactionType.Expense,
        Amount = 10m, ConvertedAmount = 10m, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
        Description = description, Note = note, CategoryId = categoryId, CounterpartyId = counterpartyId,
        TransactionDate = DateTimeOffset.UtcNow.AddMinutes(-Random.Shared.Next(1, 100000)),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    private static async Task AddAsync(TestDatabase db, Transaction tx)
    {
        Assert.True((await db.Transactions.AddAsync(tx)).IsSuccess);
        db.Context.ChangeTracker.Clear();
    }

    private static async Task<TransactionListViewModel> LoadAsync(TestDatabase db, bool withAgents = true)
    {
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]), showOverlay: _ => { },
            categoryAgent: withAgents ? db.Categories : null, counterpartyAgent: withAgents ? db.Counterparties : null);
        await vm.LoadAsync();
        return vm;
    }

    private static TransactionRowViewModel Row(TransactionListViewModel vm, string description) =>
        vm.Transactions.Single(r => r.Description == description);

    // ── The list view model ─────────────────────────────────────────────────────

    [Fact]
    public async Task ACategoryAndACounterparty_AreShownAsOneLine_WithTheDescriptionBelow()
    {
        using var db = new TestDatabase();
        var food      = await db.AddCategoryAsync("Food");
        var groceries = await db.AddCategoryAsync("Groceries", parentId: food.Id);
        var shop      = await db.AddCounterpartyAsync("Shop");
        await AddAsync(db, Tx(db, "weekly", groceries.Id, shop.Id, note: "a note"));

        var row = Row(await LoadAsync(db), "weekly");

        Assert.Equal("Food › Groceries", row.MainLead);
        Assert.Equal(", Shop", row.MainTrail);
        Assert.Equal("weekly", row.DetailLine);
        Assert.True(row.HasMainText);
        Assert.True(row.HasDetailLine);
    }

    [Fact]
    public async Task ATopLevelCategory_IsShownWithoutAPath()
    {
        using var db = new TestDatabase();
        var food = await db.AddCategoryAsync("Food");
        await AddAsync(db, Tx(db, "x", food.Id));

        var row = Row(await LoadAsync(db), "x");

        Assert.Equal("Food", row.MainLead);
        Assert.Null(row.MainTrail);
    }

    [Fact]
    public async Task ACounterpartyAlone_IsTheMainText()
    {
        using var db = new TestDatabase();
        var shop = await db.AddCounterpartyAsync("Shop");
        await AddAsync(db, Tx(db, "x", counterpartyId: shop.Id));

        var row = Row(await LoadAsync(db), "x");

        Assert.Equal("Shop", row.MainLead);
        Assert.Null(row.MainTrail);
        Assert.Equal("x", row.DetailLine);
    }

    [Fact]
    public async Task WithoutACategoryOrACounterparty_TheDescriptionIsTheMainText()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "just a description"));

        var row = Row(await LoadAsync(db), "just a description");

        Assert.Equal("just a description", row.MainLead);
        Assert.Null(row.DetailLine);
    }

    [Fact]
    public async Task ArchivedCategoriesAndCounterparties_AreShownLikeActiveOnes()
    {
        using var db = new TestDatabase();
        var old  = await db.AddCategoryAsync("Old category", isArchived: true);
        var shop = await db.AddCounterpartyAsync("Old shop", isArchived: true);
        await AddAsync(db, Tx(db, "x", old.Id, shop.Id));

        var row = Row(await LoadAsync(db), "x");

        Assert.Equal("Old category", row.MainLead);
        Assert.Equal(", Old shop", row.MainTrail);
    }

    [Fact]
    public async Task ARenamedCategoryOrCounterparty_ShowsTheNewNameAfterReloading()
    {
        using var db = new TestDatabase();
        var food = await db.AddCategoryAsync("Food");
        var shop = await db.AddCounterpartyAsync("Shop");
        await AddAsync(db, Tx(db, "x", food.Id, shop.Id));
        var vm = await LoadAsync(db);
        Assert.Equal("Food", Row(vm, "x").MainLead);

        Assert.True((await db.Categories.UpdateAsync(food with { Name = "Meals" })).IsSuccess);
        Assert.True((await db.Counterparties.UpdateAsync(shop with { Name = "Market" })).IsSuccess);
        db.Context.ChangeTracker.Clear();
        await vm.LoadAsync();

        Assert.Equal("Meals", Row(vm, "x").MainLead);
        Assert.Equal(", Market", Row(vm, "x").MainTrail);
    }

    [Fact]
    public async Task WithoutTheAgents_TheCategoryNameStillShows_ButNotTheCounterparty()
    {
        using var db = new TestDatabase();
        var food = await db.AddCategoryAsync("Food");
        var shop = await db.AddCounterpartyAsync("Shop");
        await AddAsync(db, Tx(db, "x", food.Id, shop.Id));

        var row = Row(await LoadAsync(db, withAgents: false), "x");

        Assert.Equal("Food", row.MainLead);
        Assert.Null(row.MainTrail);
    }

    [Fact]
    public async Task TheNamesAreFetchedOnlyWhenSomeTransactionNeedsThem()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "plain"));
        var categories     = new FakeCategoryAgent([]);
        var counterparties = new FakeCounterpartyAgent([]);
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]), showOverlay: _ => { },
            categoryAgent: categories, counterpartyAgent: counterparties);

        await vm.LoadAsync();

        Assert.Equal(0, categories.FetchAllCalls);
        Assert.Equal(0, counterparties.FetchAllCalls);
    }

    [Fact]
    public async Task TheNamesAreFetchedOncePerLoad_NotPerRow()
    {
        using var db = new TestDatabase();
        var food = await db.AddCategoryAsync("Food");
        var shop = await db.AddCounterpartyAsync("Shop");
        for (var i = 0; i < 5; i++)
            await AddAsync(db, Tx(db, $"row{i}", food.Id, shop.Id));
        var categories     = new FakeCategoryAgent([new Category { Id = food.Id, Name = "Food" }]);
        var counterparties = new FakeCounterpartyAgent([new Counterparty { Id = shop.Id, Name = "Shop" }]);
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]), showOverlay: _ => { },
            categoryAgent: categories, counterpartyAgent: counterparties);

        await vm.LoadAsync();

        Assert.Equal(1, categories.FetchAllCalls);
        Assert.Equal(1, counterparties.FetchAllCalls);
        Assert.Equal(5, vm.Transactions.Count);
    }

    [Fact]
    public async Task ATransferRow_KeepsItsDescription_AndTheOtherAccount()
    {
        using var db = new TestDatabase();
        Transaction Leg(Guid account, bool debit) => Tx(db, "monthly") with
        {
            AccountId = account, Type = TransactionType.Transfer, IsDebit = debit,
        };
        Assert.True((await db.Transactions.AddTransferAsync(Leg(db.AccountId, true), Leg(db.SecondAccountId, false))).IsSuccess);
        db.Context.ChangeTracker.Clear();
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]), showOverlay: _ => { },
            categoryAgent: db.Categories, counterpartyAgent: db.Counterparties,
            accountNameOf: id => id == db.SecondAccountId ? "Savings" : "Main");
        await vm.LoadAsync();

        var row = vm.Transactions.Single();

        Assert.Equal("monthly", row.MainLead);
        Assert.Null(row.DetailLine);
        Assert.Equal("→ Savings", row.TransferText);
    }

    // ── The view ────────────────────────────────────────────────────────────────

    private static async Task<(TransactionListView View, TransactionListViewModel Vm)> ShowAsync(TestDatabase db)
    {
        var vm   = await LoadAsync(db);
        var view = new TransactionListView { DataContext = vm };
        new Window { Content = view, Width = 900, Height = 900 }.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, vm);
    }

    private static List<TextBlock> NamedBlocks(Control view, string name) =>
        view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == name && t.IsEffectivelyVisible).ToList();

    private static string RunsOf(TextBlock block) => string.Concat(block.Inlines!.OfType<Run>().Select(r => r.Text));

    [Fact]
    public Task TheView_ShowsTheMainLine_WithTheCounterpartyDimmed_AndTheDescriptionBelow() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var food      = await db.AddCategoryAsync("Food");
        var groceries = await db.AddCategoryAsync("Groceries", parentId: food.Id);
        var shop      = await db.AddCounterpartyAsync("Shop");
        await AddAsync(db, Tx(db, "weekly shopping", groceries.Id, shop.Id));

        var (view, _) = await ShowAsync(db);

        var main = Assert.Single(NamedBlocks(view, "RowMainText"));
        Assert.Equal("Food › Groceries, Shop", RunsOf(main));
        var runs = main.Inlines!.OfType<Run>().ToList();
        Assert.Equal(Color.Parse("#7A7A90"), Assert.IsAssignableFrom<ISolidColorBrush>(runs[1].Foreground).Color);
        Assert.Equal(Color.Parse("#B8B8CC"), Assert.IsAssignableFrom<ISolidColorBrush>(runs[0].Foreground).Color);   // the lead keeps the colour of the block
        var detail = Assert.Single(NamedBlocks(view, "RowDetailText"));
        Assert.Equal("weekly shopping", RunsOf(detail));
    });

    [Fact]
    public Task TheView_ShowsTheDescriptionAsTheMainText_WhenThereIsNoCategoryOrCounterparty() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "lunch"));

        var (view, _) = await ShowAsync(db);

        Assert.Equal("lunch", RunsOf(Assert.Single(NamedBlocks(view, "RowMainText"))));
        Assert.Empty(NamedBlocks(view, "RowDetailText"));
    });

    [Fact]
    public Task TheView_HidesBothLines_ForARowWithNothingToShow() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, null));

        var (view, _) = await ShowAsync(db);

        Assert.Empty(NamedBlocks(view, "RowMainText"));
        Assert.Empty(NamedBlocks(view, "RowDetailText"));
    });

    [Fact]
    public Task TheView_ShowsACounterpartyAlone_WithoutADanglingSeparator() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var shop = await db.AddCounterpartyAsync("Shop");
        await AddAsync(db, Tx(db, null, counterpartyId: shop.Id));

        var (view, _) = await ShowAsync(db);

        Assert.Equal("Shop", RunsOf(Assert.Single(NamedBlocks(view, "RowMainText"))));
        Assert.Empty(NamedBlocks(view, "RowDetailText"));
    });
}
