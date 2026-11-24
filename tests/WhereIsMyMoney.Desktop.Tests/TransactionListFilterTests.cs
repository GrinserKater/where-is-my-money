using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Controls;
using WhereIsMyMoney.Desktop.Search;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Repositories;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The search box and the filters of the transaction list: the list view model and the view.</summary>
public class TransactionListFilterTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static Transaction Tx(
        TestDatabase db, string? description, decimal amount, TransactionType type = TransactionType.Expense,
        DateTime? local = null, string? note = null, Guid? categoryId = null, Guid? counterpartyId = null,
        Guid? id = null, DateTimeOffset? updatedAt = null, params Guid[] tagIds)
    {
        var date = local is { } l
            ? new DateTimeOffset(DateTime.SpecifyKind(l, DateTimeKind.Local))
            : DateTimeOffset.UtcNow;
        return new Transaction
        {
            Id = id ?? Guid.CreateVersion7(), AccountId = db.AccountId, Type = type,
            Amount = amount, ConvertedAmount = amount, Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m,
            IsDebit = type is TransactionType.Expense, Description = description, Note = note,
            CategoryId = categoryId, CounterpartyId = counterpartyId, TagIds = tagIds,
            TransactionDate = date, CreatedAt = date, UpdatedAt = updatedAt ?? date,
        };
    }

    private static async Task AddAsync(TestDatabase db, params Transaction[] transactions)
    {
        foreach (var tx in transactions)
            Assert.True((await db.Transactions.AddAsync(tx)).IsSuccess);
        db.Context.ChangeTracker.Clear();
    }

    private static TransactionListViewModel CreateVm(TestDatabase db, Action<ViewModelBase?>? showOverlay = null) => new(
        db.AccountId, "Main", "EUR", 0m, false, db.Transactions, new FakeCurrencyAgent([Eur]),
        showOverlay: showOverlay ?? (_ => { }),
        categoryAgent: db.Categories, counterpartyAgent: db.Counterparties, tagAgent: db.Tags);

    private static async Task<TransactionListViewModel> LoadedAsync(TestDatabase db)
    {
        var vm = CreateVm(db);
        await vm.LoadAsync();
        return vm;
    }

    private static List<string?> Descriptions(TransactionListViewModel vm) =>
        vm.Transactions.Select(r => r.OriginalTransaction.Description).ToList();

    private static string TextOf(IEnumerable<TextPart>? parts) => string.Concat((parts ?? []).Select(p => p.Text));

    // ── Search ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Search_KeepsOnlyTheMatchingRows_AndCountsThem()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Rent", 800m), Tx(db, "Coffee beans", 12m));
        var vm = await LoadedAsync(db);

        vm.SearchText = "coffee";

        Assert.Equal(2, vm.Transactions.Count);
        Assert.All(Descriptions(vm), d => Assert.Contains("Coffee", d));
        Assert.True(vm.IsFiltering);
        Assert.Equal("2 of 3", vm.ResultCountText);
        Assert.False(vm.ShowNoMatches);
    }

    [Fact]
    public async Task Search_AllWordsMustMatch_InAnyOrder()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee beans", 12m), Tx(db, "Coffee", 3m), Tx(db, "Beans", 4m));
        var vm = await LoadedAsync(db);

        vm.SearchText = "beans coffee";

        Assert.Equal(["Coffee beans"], Descriptions(vm));
    }

    [Fact]
    public async Task Search_LooksInTheNote_TheCategory_TheCounterpartyAndTheTags()
    {
        using var db = new TestDatabase();
        var parent   = await db.AddCategoryAsync("Food");
        var child    = await db.AddCategoryAsync("Groceries", parent.Id);
        var shop     = await db.AddCounterpartyAsync("Corner Shop");
        var tag      = await db.AddTagAsync("holiday");
        await AddAsync(db,
            Tx(db, "one", 1m, note: "birthday present"),
            Tx(db, "two", 2m, categoryId: child.Id),
            Tx(db, "three", 3m, counterpartyId: shop.Id),
            Tx(db, "four", 4m, tagIds: tag.Id),
            Tx(db, "five", 5m));
        var vm = await LoadedAsync(db);

        vm.SearchText = "birthday";
        Assert.Equal(["one"], Descriptions(vm));

        vm.SearchText = "groceries";
        Assert.Equal(["two"], Descriptions(vm));

        vm.SearchText = "corner";
        Assert.Equal(["three"], Descriptions(vm));

        vm.SearchText = "holiday";
        Assert.Equal(["four"], Descriptions(vm));
    }

    [Fact]
    public async Task Search_ANumberMatchesTheAmountExactly_AndARangeMatchesWithinIt()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "a", 10m), Tx(db, "b", 100m), Tx(db, "c", 25.5m), Tx(db, "d", 60m));
        var vm = await LoadedAsync(db);

        vm.SearchText = "10";
        Assert.Equal(["a"], Descriptions(vm));

        vm.SearchText = "10..50";
        Assert.Equal(["a", "c"], Descriptions(vm).OrderBy(d => d));

        vm.SearchText = "25,5";
        Assert.Equal(["c"], Descriptions(vm));
    }

    [Fact]
    public async Task Search_NoRowMatches_ShowsTheNoMatchesState()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m));
        var vm = await LoadedAsync(db);

        vm.SearchText = "zzz";

        Assert.Empty(vm.Transactions);
        Assert.True(vm.ShowNoMatches);
        Assert.False(vm.IsEmpty);
        Assert.Equal("0 of 1", vm.ResultCountText);
    }

    [Fact]
    public async Task AnEmptyAccount_NeverShowsTheNoMatchesState()
    {
        using var db = new TestDatabase();
        var vm = await LoadedAsync(db);

        vm.SearchText = "zzz";

        Assert.True(vm.IsEmpty);
        Assert.False(vm.ShowNoMatches);
    }

    [Fact]
    public async Task EmptyingTheSearch_BringsEveryRowBack_InTheOriginalOrder()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Rent", 800m), Tx(db, "Tea", 2m));
        var vm = await LoadedAsync(db);
        var before = Descriptions(vm);

        vm.SearchText = "tea";
        vm.SearchText = "";

        Assert.Equal(before, Descriptions(vm));
        Assert.False(vm.IsFiltering);
    }

    // ── Highlighting ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Search_HighlightsTheMatchedWordInTheRow()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Morning coffee", 3m));
        var vm = await LoadedAsync(db);

        vm.SearchText = "coffee";

        var parts = vm.Transactions.Single().MainParts!;
        Assert.Equal("coffee", Assert.Single(parts, p => p.IsMatch).Text);
        Assert.Equal("Morning coffee", TextOf(parts));
    }

    [Fact]
    public async Task ClearingTheSearch_RemovesTheHighlight()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Morning coffee", 3m));
        var vm = await LoadedAsync(db);
        vm.SearchText = "coffee";

        vm.SearchText = "";

        Assert.DoesNotContain(vm.Transactions.Single().MainParts!, p => p.IsMatch);
    }

    [Fact]
    public async Task SearchingAnAmount_HighlightsTheWholeAmount()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "a", 10m));
        var vm = await LoadedAsync(db);

        vm.SearchText = "10";

        Assert.All(vm.Transactions.Single().AmountParts!, p => Assert.True(p.IsMatch));
    }

    // ── Type filter ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task TypeFilter_KeepsTheChosenTypes_AndAllowsSeveral()
    {
        using var db = new TestDatabase();
        await AddAsync(db,
            Tx(db, "salary", 1000m, TransactionType.Income),
            Tx(db, "rent", 800m),
            Tx(db, "fix", 5m, TransactionType.BalanceAdjustment));
        var vm = await LoadedAsync(db);

        vm.FilterIncome = true;
        Assert.Equal(["salary"], Descriptions(vm));

        vm.FilterExpense = true;
        Assert.Equal(["rent", "salary"], Descriptions(vm).OrderBy(d => d));
        Assert.Equal(1, vm.ActiveFilterCount);

        vm.FilterBalanceAdjustment = true;
        Assert.Equal(3, vm.Transactions.Count);
    }

    [Fact]
    public async Task Filters_CombineWithTheSearch()
    {
        using var db = new TestDatabase();
        await AddAsync(db,
            Tx(db, "Coffee", 3m),
            Tx(db, "Coffee refund", 3m, TransactionType.Income),
            Tx(db, "Rent", 800m));
        var vm = await LoadedAsync(db);

        vm.SearchText = "coffee";
        vm.FilterIncome = true;

        Assert.Equal(["Coffee refund"], Descriptions(vm));
        Assert.Equal("1 of 3", vm.ResultCountText);
    }

    // ── Date filter ─────────────────────────────────────────────────────────────

    private static async Task<TransactionListViewModel> WithDatedRowsAsync(TestDatabase db)
    {
        await AddAsync(db,
            Tx(db, "early", 1m, local: new DateTime(2026, 11, 20, 0, 0, 0)),
            Tx(db, "midday", 2m, local: new DateTime(2026, 11, 20, 12, 30, 0)),
            Tx(db, "late", 3m, local: new DateTime(2026, 11, 20, 23, 59, 0)),
            Tx(db, "next day", 4m, local: new DateTime(2026, 11, 21, 8, 0, 0)),
            Tx(db, "other day", 5m, local: new DateTime(2026, 11, 25, 9, 0, 0)));
        return await LoadedAsync(db);
    }

    [Fact]
    public async Task FromDateAlone_WithoutATime_MeansThatWholeDay()
    {
        using var db = new TestDatabase();
        var vm = await WithDatedRowsAsync(db);

        vm.FromDate = new DateTime(2026, 11, 20);

        Assert.Equal(["early", "late", "midday"], Descriptions(vm).OrderBy(d => d));
        Assert.Equal("Whole day", vm.DateRangeHint);
    }

    [Fact]
    public async Task ToDateAlone_WithoutATime_MeansThatWholeDay()
    {
        using var db = new TestDatabase();
        var vm = await WithDatedRowsAsync(db);

        vm.ToDate = new DateTime(2026, 11, 21);

        Assert.Equal(["next day"], Descriptions(vm));
    }

    [Fact]
    public async Task OneDateWithATime_MeansExactlyThatMinute()
    {
        using var db = new TestDatabase();
        var vm = await WithDatedRowsAsync(db);

        vm.FromDate = new DateTime(2026, 11, 20);
        vm.FromHasTime = true;
        vm.FromHour = 12;
        vm.FromMinute = 30;

        Assert.Equal(["midday"], Descriptions(vm));
        Assert.Equal("Exact date and time", vm.DateRangeHint);
    }

    [Fact]
    public async Task BothDates_MeanFromTheStartOfFromToTheEndOfTo()
    {
        using var db = new TestDatabase();
        var vm = await WithDatedRowsAsync(db);

        vm.FromDate = new DateTime(2026, 11, 20);
        vm.ToDate = new DateTime(2026, 11, 21);

        Assert.Equal(["early", "late", "midday", "next day"], Descriptions(vm).OrderBy(d => d));
        Assert.Equal("20.11.2026 00:00 – 21.11.2026 23:59", vm.DateRangeHint);
    }

    [Fact]
    public async Task BothDates_WithTimes_UseTheTimes()
    {
        using var db = new TestDatabase();
        var vm = await WithDatedRowsAsync(db);

        vm.FromDate = new DateTime(2026, 11, 20);
        vm.FromHasTime = true; vm.FromHour = 12; vm.FromMinute = 0;
        vm.ToDate = new DateTime(2026, 11, 21);
        vm.ToHasTime = true; vm.ToHour = 8; vm.ToMinute = 0;

        Assert.Equal(["late", "midday", "next day"], Descriptions(vm).OrderBy(d => d));
    }

    [Fact]
    public async Task AReversedRange_MatchesNothing()
    {
        using var db = new TestDatabase();
        var vm = await WithDatedRowsAsync(db);

        vm.FromDate = new DateTime(2026, 11, 25);
        vm.ToDate = new DateTime(2026, 11, 20);

        Assert.Empty(vm.Transactions);
        Assert.True(vm.ShowNoMatches);
    }

    [Fact]
    public async Task EachDate_CountsAsOneActiveFilter_AndTheTypesTogetherAsOne()
    {
        using var db = new TestDatabase();
        var vm = await WithDatedRowsAsync(db);
        Assert.False(vm.HasActiveFilters);

        vm.FromDate = new DateTime(2026, 11, 20);
        Assert.Equal(1, vm.ActiveFilterCount);

        vm.ToDate = new DateTime(2026, 11, 21);
        vm.FilterIncome = true;
        vm.FilterExpense = true;
        Assert.Equal(3, vm.ActiveFilterCount);
        Assert.True(vm.HasActiveFilters);
    }

    // ── Clear and reset ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Clear_ResetsTheSearchAndEveryFilter()
    {
        using var db = new TestDatabase();
        var vm = await WithDatedRowsAsync(db);
        vm.SearchText = "early";
        vm.FilterExpense = true;
        vm.FromDate = new DateTime(2026, 11, 20);
        vm.FromHasTime = true; vm.FromHour = 5; vm.FromMinute = 5;
        vm.ToDate = new DateTime(2026, 11, 21);

        vm.ClearFiltersCommand.Execute(null);

        Assert.Equal("", vm.SearchText);
        Assert.False(vm.FilterExpense);
        Assert.Null(vm.FromDate);
        Assert.Null(vm.ToDate);
        Assert.False(vm.FromHasTime);
        Assert.False(vm.IsFiltering);
        Assert.False(vm.HasActiveFilters);
        Assert.Equal(5, vm.Transactions.Count);
    }

    [Fact]
    public async Task ReloadingUnchangedData_KeepsTheSearch()
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Rent", 800m));
        var vm = await LoadedAsync(db);
        vm.SearchText = "coffee";

        await vm.LoadAsync();

        Assert.Equal("coffee", vm.SearchText);
        Assert.Equal(["Coffee"], Descriptions(vm));
    }

    private static async Task<AddEditTransactionViewModel> OpenDialogAsync(
        TransactionListViewModel vm, List<ViewModelBase?> overlays, TransactionRowViewModel? edit = null)
    {
        if (edit is null) await vm.OpenAddTransactionCommand.ExecuteAsync(null);
        else await vm.RequestEditTransactionCommand.ExecuteAsync(edit);
        return (AddEditTransactionViewModel)overlays.Last()!;
    }

    private static async Task<TransactionListViewModel> WithFiltersSetAsync(TestDatabase db, List<ViewModelBase?> overlays)
    {
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Rent", 800m));
        var vm = CreateVm(db, overlays.Add);
        await vm.LoadAsync();
        vm.SearchText = "coffee";
        vm.FilterExpense = true;
        vm.FromDate = new DateTime(2020, 1, 1);
        return vm;
    }

    [Fact]
    public async Task AddingATransaction_ResetsTheSearchAndTheFilters()
    {
        using var db = new TestDatabase();
        var overlays = new List<ViewModelBase?>();
        var vm = await WithFiltersSetAsync(db, overlays);

        var dialog = await OpenDialogAsync(vm, overlays);
        dialog.AmountText = "50.00";
        await dialog.SaveCommand.ExecuteAsync(null);
        await Task.Delay(300);

        Assert.Equal("", vm.SearchText);
        Assert.False(vm.FilterExpense);
        Assert.Null(vm.FromDate);
        Assert.Equal(3, vm.Transactions.Count);
    }

    [Fact]
    public async Task CancellingTheAddDialog_KeepsTheSearchAndTheFilters()
    {
        using var db = new TestDatabase();
        var overlays = new List<ViewModelBase?>();
        var vm = await WithFiltersSetAsync(db, overlays);

        var dialog = await OpenDialogAsync(vm, overlays);
        dialog.CancelCommand.Execute(null);
        await Task.Delay(300);

        Assert.Equal("coffee", vm.SearchText);
        Assert.True(vm.FilterExpense);
        Assert.NotNull(vm.FromDate);
    }

    [Fact]
    public async Task EditingATransaction_KeepsTheSearchAndTheFilters()
    {
        using var db = new TestDatabase();
        var overlays = new List<ViewModelBase?>();
        var vm = await WithFiltersSetAsync(db, overlays);
        vm.FromDate = null;

        var dialog = await OpenDialogAsync(vm, overlays, vm.Transactions.Single());
        dialog.Description = "Coffee, edited";
        await dialog.SaveCommand.ExecuteAsync(null);
        await Task.Delay(300);

        Assert.Equal("coffee", vm.SearchText);
        Assert.True(vm.FilterExpense);
        Assert.Equal(["Coffee, edited"], Descriptions(vm));
    }

    [Fact]
    public async Task ADeletedTransaction_KeepsTheSearchAndTheFilters()
    {
        using var db = new TestDatabase();
        var overlays = new List<ViewModelBase?>();
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Coffee beans", 12m), Tx(db, "Rent", 800m));
        var vm = CreateVm(db, overlays.Add);
        await vm.LoadAsync();
        vm.SearchText = "coffee";
        vm.FilterExpense = true;

        vm.Transactions.First(r => r.OriginalTransaction.Description == "Coffee").DeleteCommand!.Execute(null);
        ((ConfirmDeleteTransactionViewModel)overlays.Last()!).ConfirmCommand.Execute(null);
        await Task.Delay(300);

        Assert.Equal("coffee", vm.SearchText);
        Assert.True(vm.FilterExpense);
        Assert.Equal(["Coffee beans"], Descriptions(vm));
    }

    [Fact]
    public async Task AnUndoneDelete_KeepsTheSearchAndTheFilters()
    {
        using var db = new TestDatabase();
        var overlays = new List<ViewModelBase?>();
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Rent", 800m));
        var vm = CreateVm(db, overlays.Add);
        await vm.LoadAsync();
        vm.Transactions.First(r => r.OriginalTransaction.Description == "Coffee").DeleteCommand!.Execute(null);
        ((ConfirmDeleteTransactionViewModel)overlays.Last()!).ConfirmCommand.Execute(null);
        await Task.Delay(300);
        vm.SearchText = "coffee";

        await vm.UndoDeleteCommand.ExecuteAsync(null);

        Assert.Equal("coffee", vm.SearchText);
        Assert.Equal(["Coffee"], Descriptions(vm));
    }

    [Fact]
    public async Task ABalanceAdjustment_ResetsTheSearchAndTheFilters()
    {
        using var db = new TestDatabase();
        var overlays = new List<ViewModelBase?>();
        var vm = await WithFiltersSetAsync(db, overlays);

        vm.BeginEditBalanceCommand.Execute(null);
        vm.PendingBalanceText = (vm.Balance + 100m).ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        await vm.ConfirmEditBalanceCommand.ExecuteAsync(null);

        Assert.Equal("", vm.SearchText);
        Assert.False(vm.FilterExpense);
        Assert.Null(vm.FromDate);
        Assert.Equal(3, vm.Transactions.Count);
    }

    // ── Switching the account ───────────────────────────────────────────────────

    private static MainViewModel CreateMain(TestDatabase db) => new(
        new AccountAgent(new AccountRepository(db.Context)),
        new AccountGroupAgent(new AccountGroupRepository(db.Context)),
        new CurrencyAgent(new CurrencyRepository(db.Context)),
        db.Transactions, db.Categories, db.Counterparties, db.Tags);

    private static AccountRowViewModel RowOf(MainViewModel main, Guid id) =>
        main.Groups.SelectMany(g => g.Accounts).First(a => a.Id == id);

    [Fact]
    public async Task SwitchingTheAccount_KeepsTheSearchTheFiltersAndThePanel()
    {
        using var db = new TestDatabase();
        var main = CreateMain(db);
        await main.LoadAsync();
        await main.SelectAccountCommand.ExecuteAsync(RowOf(main, db.AccountId));
        var first = (TransactionListViewModel)main.CurrentPage!;
        first.SearchText = "coffee";
        first.FilterIncome = true;
        first.FilterTransfer = true;
        first.FromDate = new DateTime(2026, 11, 20);
        first.FromHasTime = true; first.FromHour = 8; first.FromMinute = 15;
        first.ToDate = new DateTime(2026, 11, 22);
        first.IsFilterPanelOpen = true;

        await main.SelectAccountCommand.ExecuteAsync(RowOf(main, db.SecondAccountId));

        var second = (TransactionListViewModel)main.CurrentPage!;
        Assert.NotSame(first, second);
        Assert.Equal("coffee", second.SearchText);
        Assert.True(second.FilterIncome);
        Assert.False(second.FilterExpense);
        Assert.True(second.FilterTransfer);
        Assert.Equal(new DateTime(2026, 11, 20), second.FromDate);
        Assert.True(second.FromHasTime);
        Assert.Equal(8, second.FromHour);
        Assert.Equal(15, second.FromMinute);
        Assert.Equal(new DateTime(2026, 11, 22), second.ToDate);
        Assert.False(second.ToHasTime);
        Assert.True(second.IsFilterPanelOpen);
        Assert.True(second.IsFiltering);
    }

    [Fact]
    public async Task TheFilters_FollowYouBackAndForth_AndClearingThemSticks()
    {
        using var db = new TestDatabase();
        var main = CreateMain(db);
        await main.LoadAsync();
        await main.SelectAccountCommand.ExecuteAsync(RowOf(main, db.AccountId));
        ((TransactionListViewModel)main.CurrentPage!).SearchText = "rent";

        await main.SelectAccountCommand.ExecuteAsync(RowOf(main, db.SecondAccountId));
        var second = (TransactionListViewModel)main.CurrentPage!;
        Assert.Equal("rent", second.SearchText);
        second.ClearFiltersCommand.Execute(null);

        await main.SelectAccountCommand.ExecuteAsync(RowOf(main, db.AccountId));
        Assert.Equal("", ((TransactionListViewModel)main.CurrentPage!).SearchText);
    }

    [Fact]
    public async Task TheFirstAccountOpened_HasNoFilters()
    {
        using var db = new TestDatabase();
        var main = CreateMain(db);
        await main.LoadAsync();

        await main.SelectAccountCommand.ExecuteAsync(RowOf(main, db.AccountId));

        var page = (TransactionListViewModel)main.CurrentPage!;
        Assert.False(page.IsFiltering);
        Assert.False(page.HasActiveFilters);
        Assert.False(page.IsFilterPanelOpen);
    }

    [Fact]
    public async Task AddingFromTheAccountMenu_ResetsTheCarriedFilters_WhenATransactionIsSaved()
    {
        using var db = new TestDatabase();
        var main = CreateMain(db);
        await main.LoadAsync();
        await main.SelectAccountCommand.ExecuteAsync(RowOf(main, db.AccountId));
        ((TransactionListViewModel)main.CurrentPage!).SearchText = "coffee";

        await main.AddTransactionToAccountCommand.ExecuteAsync(RowOf(main, db.SecondAccountId));
        var page = (TransactionListViewModel)main.CurrentPage!;
        Assert.Equal("coffee", page.SearchText);   // carried to the account the dialog was opened for
        var dialog = (AddEditTransactionViewModel)main.ActiveOverlay!;
        dialog.AmountText = "20.00";
        await dialog.SaveCommand.ExecuteAsync(null);
        await Task.Delay(300);

        Assert.Equal("", page.SearchText);
        Assert.Single(page.Transactions);
    }

    // ── The view ────────────────────────────────────────────────────────────────

    private static async Task<(TransactionListView View, TransactionListViewModel Vm, Window Window)> ShowAsync(TestDatabase db)
    {
        var vm = await LoadedAsync(db);
        var view = new TransactionListView { DataContext = vm };
        var window = new Window { Content = view, Width = 1000, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, vm, window);
    }

    private static T Find<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static bool Visible(Control root, string name) =>
        root.GetVisualDescendants().OfType<Control>().Where(c => c.Name == name).Any(c => c.IsEffectivelyVisible);

    private static string? TextOfBlock(TextBlock block) =>
        block.Text ?? (block.Inlines is { Count: > 0 } ? string.Concat(block.Inlines.OfType<Run>().Select(r => r.Text)) : null);

    private static void Flush() => Dispatcher.UIThread.RunJobs();

    [Fact]
    public Task TheSearchBox_FiltersTheList_AndShowsTheCountAndClear() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Rent", 800m));
        var (view, vm, _) = await ShowAsync(db);

        Assert.True(Visible(view, "SearchBox"));
        Assert.False(Visible(view, "ResultCount"));
        Assert.False(Visible(view, "ClearFiltersButton"));

        Find<TextBox>(view, "SearchBox").Text = "coffee";
        Flush();

        Assert.Equal("coffee", vm.SearchText);
        Assert.Single(vm.Transactions);
        Assert.True(Visible(view, "ResultCount"));
        Assert.Equal("1 of 2", Find<TextBlock>(view, "ResultCount").Text);
        Assert.True(Visible(view, "ClearFiltersButton"));
    });

    [Fact]
    public Task TheClearButton_EmptiesTheSearchBox_AndBringsEveryRowBack() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Rent", 800m));
        var (view, vm, _) = await ShowAsync(db);
        Find<TextBox>(view, "SearchBox").Text = "coffee";
        Flush();

        Find<Button>(view, "ClearFiltersButton").Command!.Execute(null);
        Flush();

        Assert.Equal("", Find<TextBox>(view, "SearchBox").Text);
        Assert.Equal(2, vm.Transactions.Count);
        Assert.False(Visible(view, "ClearFiltersButton"));
        Assert.False(Visible(view, "ResultCount"));
    });

    [Fact]
    public Task WhenNothingMatches_ShowsTheNoMatchingTransactionsState() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m));
        var (view, _, _) = await ShowAsync(db);
        Assert.False(Visible(view, "NoMatches"));

        Find<TextBox>(view, "SearchBox").Text = "zzz";
        Flush();

        Assert.True(Visible(view, "NoMatches"));
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text == "No matching transactions");
    });

    [Fact]
    public Task AnEmptyAccount_HasTheSearchBoxAndTheFilters_AndShowsTheEmptyState() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm, _) = await ShowAsync(db);

        Assert.True(Visible(view, "SearchBox"));
        Assert.True(Visible(view, "FilterToggleButton"));
        vm.IsFilterPanelOpen = true;
        Flush();
        Assert.True(Visible(view, "FilterPanel"));
        Assert.False(Visible(view, "NoMatches"));
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text == "No transactions yet");
    });

    [Fact]
    public Task TheFilterButton_OpensAndClosesThePanel_WithTheTypesAndTheDates() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m));
        var (view, _, _) = await ShowAsync(db);
        Assert.False(Visible(view, "FilterPanel"));

        Find<Button>(view, "FilterToggleButton").Command!.Execute(null);
        Flush();

        Assert.True(Visible(view, "FilterPanel"));
        foreach (var name in new[] { "FilterIncomeBox", "FilterExpenseBox", "FilterTransferBox", "FilterAdjustmentBox", "FromField", "ToField" })
            Assert.True(Visible(view, name), name);

        Find<Button>(view, "FilterToggleButton").Command!.Execute(null);
        Flush();
        Assert.False(Visible(view, "FilterPanel"));
    });

    [Fact]
    public Task TheTypeCheckboxes_FilterTheList_AndTheBadgeCountsTheActiveFilters() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "salary", 1000m, TransactionType.Income), Tx(db, "rent", 800m));
        var (view, vm, _) = await ShowAsync(db);
        vm.IsFilterPanelOpen = true;
        Flush();
        Assert.False(Visible(view, "FilterBadge"));

        Find<CheckBox>(view, "FilterIncomeBox").IsChecked = true;
        Flush();

        Assert.True(vm.FilterIncome);
        Assert.Equal(["salary"], Descriptions(vm));
        Assert.True(Visible(view, "FilterBadge"));
        Assert.Equal("1", Find<Border>(view, "FilterBadge").GetVisualDescendants().OfType<TextBlock>().Single().Text);
    });

    [Fact]
    public Task ThePanelDateFields_FeedTheFilter_AndShowTheHint() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db,
            Tx(db, "in", 1m, local: new DateTime(2026, 11, 20, 12, 0, 0)),
            Tx(db, "out", 2m, local: new DateTime(2026, 11, 22, 12, 0, 0)));
        var (view, vm, _) = await ShowAsync(db);
        vm.IsFilterPanelOpen = true;
        Flush();
        var from = Find<DateTimeField>(view, "FromField");
        Assert.True(from.AllowEmptyTime);
        Assert.True(from.CanClearDate);
        Assert.False(from.HasTime);
        Assert.False(Visible(view, "DateRangeHintText"));

        from.SelectedDate = new DateTime(2026, 11, 20);
        Flush();

        Assert.Equal(new DateTime(2026, 11, 20), vm.FromDate);
        Assert.Equal(["in"], Descriptions(vm));
        Assert.True(Visible(view, "DateRangeHintText"));
        Assert.Equal("Whole day", Find<TextBlock>(view, "DateRangeHintText").Text);
    });

    [Fact]
    public Task TheRowText_ShowsTheMatchHighlighted() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Morning coffee", 3m));
        var (view, _, _) = await ShowAsync(db);

        Find<TextBox>(view, "SearchBox").Text = "coffee";
        Flush();

        var main = view.GetVisualDescendants().OfType<HighlightedTextBlock>().Single(b => b.Name == "RowMainText");
        var match = Assert.Single(main.Inlines!.OfType<Run>(), r => r.Background is not null);
        Assert.Equal("coffee", match.Text);
        Assert.Equal("Morning coffee", TextOfBlock(main));
    });

    // ── Cmd/Ctrl+F ──────────────────────────────────────────────────────────────

    [Fact]
    public Task FocusSearch_PutsTheCursorInTheSearchBox() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m));
        var (view, _, _) = await ShowAsync(db);
        Find<TextBox>(view, "SearchBox").Text = "cof";

        Assert.True(view.FocusSearch());
        Flush();

        var box = Find<TextBox>(view, "SearchBox");
        Assert.True(box.IsFocused);
        Assert.Equal(0, box.SelectionStart);
        Assert.Equal(3, box.SelectionEnd);
    });

    [Fact]
    public Task FocusSearch_Works_AlsoOnAnAccountWithoutTransactions() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, _, _) = await ShowAsync(db);

        Assert.True(view.FocusSearch());
        Flush();
        Assert.True(Find<TextBox>(view, "SearchBox").IsFocused);
    });

    [Fact]
    public Task AnEmptyAccount_WithCarriedFilters_ShowsThePanelAndClear_ButNoCount() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        var (view, vm, _) = await ShowAsync(db);

        vm.RestoreFilterState(new TransactionFilterState(
            "coffee", true, false, false, false, null, false, 0, 0, null, false, 0, 0, IsFilterPanelOpen: true));
        Flush();

        Assert.True(Visible(view, "FilterPanel"));
        Assert.True(Visible(view, "SearchBox"));
        Assert.Equal("coffee", Find<TextBox>(view, "SearchBox").Text);
        Assert.True(Visible(view, "ClearFiltersButton"));
        Assert.True(Visible(view, "FilterBadge"));
        Assert.False(Visible(view, "ResultCount"));
        Assert.False(Visible(view, "NoMatches"));
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text == "No transactions yet");
    });

    [Fact]
    public Task AnArchivedAccount_HasTheSearchBoxAndTheFilters_AndSearches() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m), Tx(db, "Rent", 800m));
        var vm = new TransactionListViewModel(
            db.AccountId, "Main", "EUR", 0m, true, db.Transactions, new FakeCurrencyAgent([Eur]),
            showOverlay: _ => { });
        await vm.LoadAsync();
        var view = new TransactionListView { DataContext = vm };
        new Window { Content = view, Width = 1000, Height = 800 }.Show();
        Flush();
        Assert.True(vm.IsReadOnly);

        Assert.True(Visible(view, "SearchBox"));
        Assert.True(Visible(view, "FilterToggleButton"));
        Find<TextBox>(view, "SearchBox").Text = "coffee";
        Flush();
        Assert.Single(vm.Transactions);
        Assert.True(Visible(view, "ResultCount"));
    });

    private static async Task<(MainWindow Window, MainViewModel Vm)> ShowMainAsync(TestDatabase db)
    {
        var vm = new MainViewModel(
            new AccountAgent(new AccountRepository(db.Context)),
            new AccountGroupAgent(new AccountGroupRepository(db.Context)),
            new CurrencyAgent(new CurrencyRepository(db.Context)),
            db.Transactions, db.Categories, db.Counterparties, db.Tags);
        await vm.LoadAsync();
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());   // the test application has none of the real one's data templates
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var row = vm.Groups.SelectMany(g => g.Accounts).First(a => a.Id == db.AccountId);
        await vm.SelectAccountCommand.ExecuteAsync(row);
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers)
    {
        window.KeyPress(key, modifiers, PhysicalKey.F, null);
        window.KeyRelease(key, modifiers, PhysicalKey.F, null);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(RawInputModifiers.Control)]
    [InlineData(RawInputModifiers.Meta)]
    public Task CtrlOrCmdF_FocusesTheSearchBox(RawInputModifiers modifiers) => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m));
        var (window, _) = await ShowMainAsync(db);

        Press(window, Key.F, modifiers);

        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "SearchBox");
        Assert.True(box.IsFocused);
    });

    [Fact]
    public Task PlainF_DoesNotMoveTheFocus() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m));
        var (window, _) = await ShowMainAsync(db);

        Press(window, Key.F, RawInputModifiers.None);

        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "SearchBox");
        Assert.False(box.IsFocused);
    });

    [Fact]
    public Task CtrlF_DoesNothing_WhileADialogIsOpen() => UiTest.Run(async () =>
    {
        using var db = new TestDatabase();
        await AddAsync(db, Tx(db, "Coffee", 3m));
        var (window, vm) = await ShowMainAsync(db);
        vm.ActiveOverlay = new ConfirmDeleteTransactionViewModel("10.00", "01.11.2026", () => { }, () => { });
        Dispatcher.UIThread.RunJobs();

        Press(window, Key.F, RawInputModifiers.Control);

        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "SearchBox");
        Assert.False(box.IsFocused);
    });
}
