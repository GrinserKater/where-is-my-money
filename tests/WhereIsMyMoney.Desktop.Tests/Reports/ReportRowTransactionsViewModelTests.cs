using System.Globalization;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The list of the transactions of a row of a report (#24): the window, the pages, and the click on a row that opens it.</summary>
public class ReportRowTransactionsViewModelTests
{
    private static readonly Guid MainAccountId    = Guid.CreateVersion7();
    private static readonly Guid SavingsAccountId = Guid.CreateVersion7();

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    private static Transaction Tx(decimal amount, Guid? accountId = null, Guid? categoryId = null, Guid? counterpartyId = null, params Guid[] tagIds) => new()
    {
        Id                  = Guid.CreateVersion7(),
        AccountId           = accountId ?? MainAccountId,
        Type                = TransactionType.Expense,
        Amount              = amount,
        ConvertedAmount     = amount,
        AccountCurrencyCode = "CHF",
        IsDebit             = true,
        CategoryId          = categoryId,
        CounterpartyId      = counterpartyId,
        TagIds              = tagIds,
        TransactionDate     = new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero),
    };

    private static ReportRowRequest Request(ReportRowKind kind = ReportRowKind.Category, Guid? id = null, bool grouped = false) => new(
        "Drain · By category", "This month", new ReportFilter(ReportPeriod.AllTime), TransactionType.Expense, kind, "CHF", id, "Gifts", grouped);

    private static string? AccountName(Guid id) =>
        id == MainAccountId ? "Main" : id == SavingsAccountId ? "Savings" : null;

    private static ReportRowTransactionsViewModel Create(
        FakeReportAgent agent, ReportRowRequest? request = null, Action? onClose = null,
        IReadOnlyList<Category>? categories = null, IReadOnlyList<Counterparty>? counterparties = null, IReadOnlyList<Tag>? tags = null) => new(
        request ?? Request(), agent, new FakeCategoryAgent(categories ?? []), new FakeCounterpartyAgent(counterparties ?? []),
        new FakeTagAgent(tags ?? []), AccountName, onClose ?? (() => { }));

    // ── The first page and the header ───────────────────────────────────────────────────

    [Fact]
    public async Task Load_ListsTheTransactionsOfTheRow_AndSaysHowManyThereAreAndWhatTheyAddUpTo()
    {
        var agent = new FakeReportAgent { RowTransactions = [Tx(100m), Tx(30m), Tx(8m)] };
        var vm    = Create(agent);

        await vm.LoadAsync();

        Assert.Equal(3, vm.Rows.Count);
        Assert.Equal($"3 transactions · {Money(138m)} CHF", vm.Summary);
        Assert.Equal("Gifts", vm.Title);
        Assert.Equal("Drain · By category · This month", vm.Subtitle);
        Assert.True(vm.IsLoaded);
        Assert.False(vm.IsLoading);
        Assert.Null(vm.Error);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.HasMore);
    }

    [Fact]
    public async Task OneTransaction_IsSaidInTheSingular()
    {
        var vm = Create(new FakeReportAgent { RowTransactions = [Tx(8m)] });

        await vm.LoadAsync();

        Assert.Equal($"1 transaction · {Money(8m)} CHF", vm.Summary);
    }

    [Fact]
    public async Task TheHeader_IsEmptyUntilTheFirstAnswerComes()
    {
        var vm = Create(new FakeReportAgent { RowTransactions = [Tx(8m)] });

        Assert.Equal(string.Empty, vm.Summary);
        Assert.False(vm.IsLoaded);
        Assert.False(vm.IsEmpty);

        await vm.LoadAsync();

        Assert.NotEqual(string.Empty, vm.Summary);
    }

    [Fact]
    public async Task TheTotalIsWhatTheAgentSays_NotWhatThePageAddsUpTo()
    {
        var transactions = Enumerable.Range(0, ReportRowTransactionsViewModel.PageSize + 5).Select(_ => Tx(1m)).ToList();
        var vm = Create(new FakeReportAgent { RowTransactions = transactions, RowTotal = 105m });

        await vm.LoadAsync();

        Assert.Equal(ReportRowTransactionsViewModel.PageSize, vm.Rows.Count);
        Assert.Equal($"{ReportRowTransactionsViewModel.PageSize + 5} transactions · {Money(105m)} CHF", vm.Summary);
    }

    [Fact]
    public async Task ARowWithNoTransactions_SaysSo()
    {
        var vm = Create(new FakeReportAgent());

        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.Empty(vm.Rows);
        Assert.False(vm.HasMore);
    }

    // ── What the agent is asked ─────────────────────────────────────────────────────────

    [Fact]
    public async Task ARowOfACategory_AsksForTheCategory_WithTheFilterTheTypeTheCurrencyAndTheGrouping()
    {
        var category = Guid.CreateVersion7();
        var agent    = new FakeReportAgent { RowTransactions = [Tx(8m)] };
        var request  = Request(ReportRowKind.Category, category, grouped: true);
        var vm       = Create(agent, request);

        await vm.LoadAsync();

        var call = Assert.Single(agent.RowCalls);
        Assert.True(call.ByCategory);
        Assert.Equal(request.Filter, call.Filter);
        Assert.Equal(TransactionType.Expense, call.Type);
        Assert.Equal("CHF", call.CurrencyCode);
        Assert.Equal(category, call.Id);
        Assert.True(call.Grouped);
        Assert.Equal(0, call.Skip);
        Assert.Equal(ReportRowTransactionsViewModel.PageSize, call.Take);
    }

    [Fact]
    public async Task ARowOfACounterparty_AsksForTheCounterparty()
    {
        var counterparty = Guid.CreateVersion7();
        var agent        = new FakeReportAgent { RowTransactions = [Tx(8m)] };
        var vm           = Create(agent, Request(ReportRowKind.Counterparty, counterparty));

        await vm.LoadAsync();

        var call = Assert.Single(agent.RowCalls);
        Assert.False(call.ByCategory);
        Assert.Equal(counterparty, call.Id);
        Assert.False(call.Grouped);
    }

    [Fact]
    public async Task TheRowWithoutACategory_AsksForNoCategory()
    {
        var agent = new FakeReportAgent { RowTransactions = [Tx(8m)] };
        var vm    = Create(agent, Request(ReportRowKind.Category, id: null));

        await vm.LoadAsync();

        Assert.Null(Assert.Single(agent.RowCalls).Id);
    }

    // ── The pages ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WhenThereAreMoreTransactionsThanAPage_TheFirstPageComesFirst_AndShowMoreAddsTheNext()
    {
        var size         = ReportRowTransactionsViewModel.PageSize;
        var transactions = Enumerable.Range(0, size * 2 + 30).Select(i => Tx(i + 1)).ToList();
        var agent        = new FakeReportAgent { RowTransactions = transactions };
        var vm           = Create(agent);

        await vm.LoadAsync();

        Assert.Equal(size, vm.Rows.Count);
        Assert.True(vm.HasMore);
        Assert.True(vm.ShowMoreCommand.CanExecute(null));

        await vm.ShowMoreCommand.ExecuteAsync(null);

        Assert.Equal(size * 2, vm.Rows.Count);
        Assert.Equal([0, size], agent.RowCalls.Select(c => c.Skip).ToArray());
        Assert.True(vm.HasMore);

        await vm.ShowMoreCommand.ExecuteAsync(null);

        Assert.Equal(size * 2 + 30, vm.Rows.Count);
        Assert.Equal(transactions.Select(t => t.Id).ToArray(), vm.Rows.Select(r => r.Id).ToArray());
        Assert.False(vm.HasMore);
        Assert.False(vm.ShowMoreCommand.CanExecute(null));
    }

    [Fact]
    public async Task ExactlyOnePage_HasNoShowMore()
    {
        var transactions = Enumerable.Range(0, ReportRowTransactionsViewModel.PageSize).Select(_ => Tx(1m)).ToList();
        var vm           = Create(new FakeReportAgent { RowTransactions = transactions });

        await vm.LoadAsync();

        Assert.False(vm.HasMore);
        Assert.False(vm.ShowMoreCommand.CanExecute(null));
    }

    // ── Failures ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task WhenTheFirstPageCannotBeRead_TheErrorIsSaid_AndNothingElse()
    {
        var vm = Create(new FakeReportAgent { RowTransactions = [Tx(8m)], FailRows = true });

        await vm.LoadAsync();

        Assert.NotNull(vm.Error);
        Assert.Empty(vm.Rows);
        Assert.Equal(string.Empty, vm.Summary);
        Assert.False(vm.IsEmpty);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task WhenAnotherPageCannotBeRead_TheRowsStay_TheErrorIsSaid_AndShowMoreCanBePressedAgain()
    {
        var size   = ReportRowTransactionsViewModel.PageSize;
        var agent  = new FakeReportAgent { RowTransactions = Enumerable.Range(0, size + 10).Select(_ => Tx(1m)).ToList() };
        var vm     = Create(agent);
        await vm.LoadAsync();

        agent.FailRows = true;
        await vm.ShowMoreCommand.ExecuteAsync(null);

        Assert.NotNull(vm.Error);
        Assert.Equal(size, vm.Rows.Count);
        Assert.NotEqual(string.Empty, vm.Summary);
        Assert.True(vm.ShowMoreCommand.CanExecute(null));

        agent.FailRows = false;
        await vm.ShowMoreCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
        Assert.Equal(size + 10, vm.Rows.Count);
    }

    // ── The rows ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheRows_SayTheAccount_TheCategory_TheCounterpartyAndTheAmountInTheCurrencyOfTheCard()
    {
        var parent       = new Category { Id = Guid.CreateVersion7(), Name = "Family" };
        var child        = new Category { Id = Guid.CreateVersion7(), Name = "Gifts", ParentId = parent.Id };
        var counterparty = new Counterparty { Id = Guid.CreateVersion7(), Name = "Toy shop" };
        var agent        = new FakeReportAgent
        {
            RowTransactions = [Tx(8m, SavingsAccountId, child.Id, counterparty.Id), Tx(30m, MainAccountId)],
        };
        var vm = Create(agent, categories: [parent, child], counterparties: [counterparty]);

        await vm.LoadAsync();

        var first = vm.Rows[0];
        Assert.Equal("Savings", first.AccountName);
        Assert.True(first.HasAccountName);
        Assert.Equal("Family › Gifts", first.MainLead);
        Assert.Equal(", Toy shop", first.MainTrail);
        Assert.Equal($"-{Money(8m)} CHF", first.AmountDisplay);
        Assert.Equal("Main", vm.Rows[1].AccountName);
    }

    [Fact]
    public async Task TheRows_HaveNoButtonsToEditOrDelete()
    {
        var vm = Create(new FakeReportAgent { RowTransactions = [Tx(8m)] });

        await vm.LoadAsync();

        Assert.Null(vm.Rows[0].EditCommand);
        Assert.Null(vm.Rows[0].DeleteCommand);
    }

    [Fact]
    public async Task ARowOfAnAccountThatIsNotKnown_SaysNoAccount()
    {
        var vm = Create(new FakeReportAgent { RowTransactions = [Tx(8m, Guid.CreateVersion7())] });

        await vm.LoadAsync();

        Assert.False(vm.Rows[0].HasAccountName);
    }

    [Fact]
    public async Task TheNamesAreReadOnce_NotWithEveryPage()
    {
        var categories = new FakeCategoryAgent([]);
        var size       = ReportRowTransactionsViewModel.PageSize;
        var agent      = new FakeReportAgent { RowTransactions = Enumerable.Range(0, size + 1).Select(_ => Tx(1m)).ToList() };
        var vm         = new ReportRowTransactionsViewModel(
            Request(), agent, categories, new FakeCounterpartyAgent([]), new FakeTagAgent([]), AccountName, () => { });

        await vm.LoadAsync();
        await vm.ShowMoreCommand.ExecuteAsync(null);

        Assert.Equal(1, categories.FetchAllCalls);
    }

    // ── Closing ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheCloseButton_ClosesTheList()
    {
        var closed = 0;
        var vm     = Create(new FakeReportAgent(), onClose: () => closed++);

        vm.CloseCommand.Execute(null);

        Assert.Equal(1, closed);
    }

    // ── A click on a row of a report ────────────────────────────────────────────────────

    private static CurrencyFacet Facet(string currency, Guid? rowId, string name) => new()
    {
        CurrencyCode = currency,
        Total        = 10m,
        Rows         = [new FacetRow { Id = rowId, Name = name, Amount = 10m, Share = 1m }],
    };

    [Fact]
    public async Task AClickOnARowOfDrainByCategory_AsksForTheExpensesOfTheCategoryOfTheCardAsItIsGrouped()
    {
        var category = Guid.CreateVersion7();
        var vm       = new DrainByCategoryViewModel(new FakeReportAgent { Spending = [Facet("EUR", category, "Gifts"), Facet("CHF", null, FacetRow.NoCategoryName)] });
        var requests = new List<ReportRowRequest>();
        vm.RowOpener = requests.Add;
        await vm.LoadAsync();

        vm.Currencies[0].Rows[0].OpenCommand!.Execute(null);
        vm.GroupSubcategories = true;
        await vm.ReloadTask;
        vm.Currencies[1].Rows[0].OpenCommand!.Execute(null);

        Assert.Equal(2, requests.Count);
        var first = requests[0];
        Assert.Equal(ReportRowKind.Category, first.Kind);
        Assert.Equal(TransactionType.Expense, first.Type);
        Assert.Equal("EUR", first.CurrencyCode);
        Assert.Equal(category, first.Id);
        Assert.Equal("Gifts", first.Name);
        Assert.Equal("Drain · By category", first.ReportTitle);
        Assert.Equal(vm.PeriodText, first.PeriodText);
        Assert.False(first.GroupSubcategories);

        var second = requests[1];
        Assert.Equal("CHF", second.CurrencyCode);
        Assert.Null(second.Id);
        Assert.True(second.GroupSubcategories);
    }

    [Fact]
    public async Task AClickOnARowOfGainByCategory_AsksForTheIncome()
    {
        var vm       = new GainByCategoryViewModel(new FakeReportAgent { Spending = [Facet("EUR", Guid.CreateVersion7(), "Salary")] });
        var requests = new List<ReportRowRequest>();
        vm.RowOpener = requests.Add;
        await vm.LoadAsync();

        vm.Currencies[0].Rows[0].OpenCommand!.Execute(null);

        var request = Assert.Single(requests);
        Assert.Equal(ReportRowKind.Category, request.Kind);
        Assert.Equal(TransactionType.Income, request.Type);
        Assert.Equal("Gain · By category", request.ReportTitle);
    }

    [Fact]
    public async Task AClickOnARowOfDrainByPlace_AsksForTheExpensesOfTheCounterparty()
    {
        var counterparty = Guid.CreateVersion7();
        var vm           = new DrainByPlaceViewModel(new FakeReportAgent { Spending = [Facet("EUR", counterparty, "Toy shop")] });
        var requests     = new List<ReportRowRequest>();
        vm.RowOpener = requests.Add;
        await vm.LoadAsync();

        vm.Currencies[0].Rows[0].OpenCommand!.Execute(null);

        var request = Assert.Single(requests);
        Assert.Equal(ReportRowKind.Counterparty, request.Kind);
        Assert.Equal(TransactionType.Expense, request.Type);
        Assert.Equal(counterparty, request.Id);
        Assert.False(request.GroupSubcategories);
    }

    [Fact]
    public async Task AClickOnARowOfGainByPayer_AsksForTheIncomeOfTheCounterparty()
    {
        var vm       = new GainByPayerViewModel(new FakeReportAgent { Spending = [Facet("EUR", null, FacetRow.NoPayerName)] });
        var requests = new List<ReportRowRequest>();
        vm.RowOpener = requests.Add;
        await vm.LoadAsync();

        vm.Currencies[0].Rows[0].OpenCommand!.Execute(null);

        var request = Assert.Single(requests);
        Assert.Equal(ReportRowKind.Counterparty, request.Kind);
        Assert.Equal(TransactionType.Income, request.Type);
        Assert.Null(request.Id);
    }

    [Fact]
    public async Task TheRequest_CarriesTheFilterOfTheReportAsItIsWhenTheRowIsClicked()
    {
        var filters  = new ReportFilters();
        var vm       = new DrainByPlaceViewModel(new FakeReportAgent { Spending = [Facet("EUR", Guid.CreateVersion7(), "Toy shop")] }, filters: filters);
        var requests = new List<ReportRowRequest>();
        vm.RowOpener = requests.Add;
        await vm.LoadAsync();

        vm.Currencies[0].Rows[0].OpenCommand!.Execute(null);

        Assert.Equal(new ReportFilter(vm.Period.Period, filters.ChosenCategories, filters.ChosenAccounts, filters.ChosenTags, filters.ChosenCurrencies), requests[0].Filter);
    }

    [Fact]
    public async Task AReportThatNoOneListensTo_CanBeClickedWithoutHarm()
    {
        var vm = new DrainByCategoryViewModel(new FakeReportAgent { Spending = [Facet("EUR", Guid.CreateVersion7(), "Gifts")] });
        await vm.LoadAsync();

        vm.Currencies[0].Rows[0].OpenCommand!.Execute(null);

        Assert.True(vm.Currencies[0].Rows[0].CanOpen);
    }

    [Fact]
    public void ARowOfACardWithoutWhatToDo_CannotBeOpened()
    {
        var tile = new CurrencyTileViewModel(Facet("EUR", Guid.CreateVersion7(), "Gifts"), new ReportDisplay(), TileChart.DrainColor);

        Assert.Null(tile.Rows[0].OpenCommand);
        Assert.False(tile.Rows[0].CanOpen);
    }

    // ── The main window ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AClickOnARow_OpensTheListOfItsTransactionsOverTheReport_FromTheDatabase()
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        var food     = await db.AddCategoryAsync("Food");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        await db.AddTransactionAsync(categoryId: gifts.Id);
        await db.AddTransactionAsync(categoryId: food.Id);
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        var row    = report.Currencies[0].Rows.Single(r => r.Name == "Gifts");

        row.OpenCommand!.Execute(null);
        await vm.ReportRowTask;

        var list = Assert.IsType<ReportRowTransactionsViewModel>(vm.ActiveOverlay);
        Assert.Same(report, vm.CurrentPage);
        Assert.Equal("Gifts", list.Title);
        Assert.Equal(2, list.Rows.Count);
        Assert.All(list.Rows, r => Assert.Equal("Main", r.AccountName));
        Assert.Equal($"2 transactions · {Money(20m)} EUR", list.Summary);
    }

    [Fact]
    public async Task AClickOnARowOfAPayer_ListsTheIncomeOfTheCounterparty()
    {
        using var db = new TestDatabase();
        var employer = await db.AddCounterpartyAsync("Employer", CounterpartyKind.Payer);
        await db.AddIncomeAsync(counterpartyId: employer.Id);
        await db.AddIncomeAsync();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        await vm.OpenGainByPayerCommand.ExecuteAsync(null);
        var report = Assert.IsType<GainByPayerViewModel>(vm.CurrentPage);

        report.Currencies[0].Rows.Single(r => r.Name == "Employer").OpenCommand!.Execute(null);
        await vm.ReportRowTask;

        var list = Assert.IsType<ReportRowTransactionsViewModel>(vm.ActiveOverlay);
        Assert.Single(list.Rows);
        Assert.Equal($"1 transaction · {Money(10m)} EUR", list.Summary);
    }

    [Fact]
    public async Task TheListOfARowWithoutACategory_HoldsTheTransactionsWithoutOne()
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        await db.AddTransactionAsync();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);

        report.Currencies[0].Rows.Single(r => r.Name == FacetRow.NoCategoryName).OpenCommand!.Execute(null);
        await vm.ReportRowTask;

        var list = Assert.IsType<ReportRowTransactionsViewModel>(vm.ActiveOverlay);
        Assert.Single(list.Rows);
        Assert.Equal(FacetRow.NoCategoryName, list.Title);
    }

    [Fact]
    public async Task TheCloseButtonAndEscape_CloseTheList_AndTheReportStays()
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        var row    = report.Currencies[0].Rows[0];

        row.OpenCommand!.Execute(null);
        await vm.ReportRowTask;
        ((ReportRowTransactionsViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Same(report, vm.CurrentPage);

        row.OpenCommand!.Execute(null);
        await vm.ReportRowTask;
        Assert.NotNull(vm.ActiveOverlay);
        vm.CloseOverlayCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        Assert.Same(report, vm.CurrentPage);
    }

    [Fact]
    public async Task AClickOnARow_DoesNothingWhileAnotherWindowIsOpen()
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        vm.ShowAboutCommand.Execute(null);
        var about = vm.ActiveOverlay;

        report.Currencies[0].Rows[0].OpenCommand!.Execute(null);

        Assert.Same(about, vm.ActiveOverlay);
    }

    [Fact]
    public async Task EveryRowOfTheReport_IsListedWithTheTransactionsThatAddUpToItsAmount()
    {
        using var db = new TestDatabase();
        var gifts    = await db.AddCategoryAsync("Gifts");
        var food     = await db.AddCategoryAsync("Food");
        await db.AddTransactionAsync(categoryId: gifts.Id);
        await db.AddTransactionAsync(categoryId: gifts.Id);
        await db.AddTransactionAsync(categoryId: food.Id);
        await db.AddTransactionAsync();
        var vm = db.CreateMainViewModel();
        await vm.LoadAsync();
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);

        foreach (var row in report.Currencies[0].Rows)
        {
            row.OpenCommand!.Execute(null);
            await vm.ReportRowTask;
            var list = (ReportRowTransactionsViewModel)vm.ActiveOverlay!;
            Assert.Equal($"{row.AmountDisplay} EUR", list.Summary[(list.Summary.IndexOf('·') + 2)..]);
            vm.CloseOverlayCommand.Execute(null);
        }
    }
}
