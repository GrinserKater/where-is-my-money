using System.ComponentModel;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The reports and the filters (#87): what they ask the agent for, when they load again, what they say when nothing matches.</summary>
public class ReportFiltersReportsTests
{
    private static readonly Guid Food = Guid.CreateVersion7();
    private static readonly Guid Cars = Guid.CreateVersion7();

    private static ReportPeriodSelection Period() =>
        new(new StillClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));

    private static ReportFilters Filters()
    {
        var filters = new ReportFilters();
        filters.Load([new Category { Id = Food, Name = "Food" }, new Category { Id = Cars, Name = "Cars" }]);
        return filters;
    }

    public static TheoryData<Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase>> AllReports() => new()
    {
        (a, p, f) => new DrainByCategoryViewModel(a, p, f),
        (a, p, f) => new DrainByPlaceViewModel(a, p, f),
        (a, p, f) => new GainByCategoryViewModel(a, p, f),
        (a, p, f) => new GainByPayerViewModel(a, p, f),
    };

    // ── what a report asks for ──────────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task EveryReportAsksTheAgentForTheChosenCategories(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = Filters();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.NoCategory.IsChecked = true;
        using var vm = create(agent, Period(), filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(new CategoryFilter([Food], includeNone: true), filter.Categories);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task WithNothingChosen_EveryReportAsksForAllTheCategories(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent = new FakeReportAgent();
        using var vm = create(agent, Period(), Filters());

        await vm.LoadAsync();

        Assert.True(Assert.Single(agent.Filters).Categories.IsEmpty);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task TheDaysOfTheFirstAndTheLastTransaction_AreAskedForTheChosenCategoriesToo(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent  = new FakeReportAgent();
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = Filters();
        filters.Categories.Single(c => c.Id == Cars).IsChecked = true;
        using var vm = create(agent, period, filters);

        await vm.LoadAsync();

        Assert.Equal(new CategoryFilter([Cars], includeNone: false), Assert.Single(agent.DaysFilters).Categories);
    }

    [Fact]
    public async Task AReportBuiltWithoutFilters_CountsAllTheCategories()
    {
        var agent = new FakeReportAgent();
        using var vm = new DrainByCategoryViewModel(agent);

        await vm.LoadAsync();

        Assert.True(Assert.Single(agent.Filters).Categories.IsEmpty);
        Assert.False(vm.Filters.IsActive);
    }

    [Fact]
    public async Task TheFiltersAndThePeriod_AreAskedForTogether()
    {
        var agent   = new FakeReportAgent();
        var period  = Period();
        period.Kind = ReportPeriodKind.LastMonth;
        var filters = Filters();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        using var vm = new DrainByPlaceViewModel(agent, period, filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(ReportPeriod.LastMonth, filter.Period);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), filter.Categories);
    }

    // ── when a report loads again ───────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task AChangeOfTheFilters_LoadsTheOpenReportAgain(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = Filters();
        using var vm = create(agent, Period(), filters);
        await vm.LoadAsync();

        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        await vm.ReloadTask;

        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), agent.Filters[1].Categories);
    }

    [Fact]
    public async Task Clear_LoadsTheOpenReportAgainOnce()
    {
        var agent   = new FakeReportAgent();
        var filters = Filters();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.Categories.Single(c => c.Id == Cars).IsChecked = true;
        using var vm = new DrainByPlaceViewModel(agent, Period(), filters);
        await vm.LoadAsync();

        filters.ClearCommand.Execute(null);
        await vm.ReloadTask;

        Assert.Equal(2, agent.Filters.Count);
        Assert.True(agent.Filters[1].Categories.IsEmpty);
    }

    [Fact]
    public async Task AClosedReport_NoLongerFollowsTheFilters()
    {
        var agent   = new FakeReportAgent();
        var filters = Filters();
        var vm      = new DrainByPlaceViewModel(agent, Period(), filters);
        await vm.LoadAsync();
        vm.Dispose();

        filters.Categories.Single(c => c.Id == Food).IsChecked = true;

        Assert.Single(agent.Filters);
    }

    [Fact]
    public async Task ASlowAnswerForOldFilters_NeverReplacesTheNewerOne()
    {
        var agent   = new FakeReportAgent { Manual = true };
        var filters = Filters();
        using var vm = new DrainByPlaceViewModel(agent, Period(), filters);
        var first = vm.LoadAsync();

        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        var second = vm.ReloadTask;
        agent.Pending[1].SetResult(WhereIsMyMoney.Shared.Results.Result<IReadOnlyList<CurrencyFacet>>.Success(
            [new CurrencyFacet { CurrencyCode = "EUR", Total = 5m, Rows = [new FacetRow { Name = "Food", Amount = 5m, Share = 1m }] }]));
        await second;
        agent.Pending[0].SetResult(WhereIsMyMoney.Shared.Results.Result<IReadOnlyList<CurrencyFacet>>.Success(
            [new CurrencyFacet { CurrencyCode = "EUR", Total = 99m, Rows = [new FacetRow { Name = "Other", Amount = 99m, Share = 1m }] }]));
        await first;

        Assert.Equal("5.00", Assert.Single(vm.Currencies).TotalDisplay.Replace(',', '.'));
    }

    // ── what an empty report says ───────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, "No expenses in this period.")]
    [InlineData(1, "No expenses in this period.")]
    public void WithoutAFilter_TheEmptyReportSaysWhatItSaidBefore(int report, string text)
    {
        var vm = report == 0
            ? (ReportViewModelBase)new DrainByCategoryViewModel(new FakeReportAgent(), Period(), Filters())
            : new DrainByPlaceViewModel(new FakeReportAgent(), Period(), Filters());

        Assert.Equal(text, vm.EmptyText);
        vm.Dispose();
    }

    [Fact]
    public void WithAFilter_TheEmptyDrainReportSaysNoExpensesMatch()
    {
        var filters = Filters();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;

        using var byCategory = new DrainByCategoryViewModel(new FakeReportAgent(), Period(), filters);
        using var byPlace    = new DrainByPlaceViewModel(new FakeReportAgent(), Period(), filters);

        Assert.Equal("No expenses match the filters.", byCategory.EmptyText);
        Assert.Equal("No expenses match the filters.", byPlace.EmptyText);
    }

    [Fact]
    public void WithAFilter_TheEmptyGainReportSaysNoIncomeMatches()
    {
        var filters = Filters();
        filters.NoCategory.IsChecked = true;

        using var byCategory = new GainByCategoryViewModel(new FakeReportAgent(), Period(), filters);
        using var byPayer    = new GainByPayerViewModel(new FakeReportAgent(), Period(), filters);

        Assert.Equal("No income matches the filters.", byCategory.EmptyText);
        Assert.Equal("No income matches the filters.", byPayer.EmptyText);
    }

    [Fact]
    public void WithAFilterAndNoPeriod_TheEmptyReportStillSaysNothingMatches()
    {
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = Filters();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;

        using var vm = new DrainByCategoryViewModel(new FakeReportAgent(), period, filters);

        Assert.Equal("No expenses match the filters.", vm.EmptyText);
    }

    [Fact]
    public void TheEmptyText_ChangesWithTheFilters_AndTheViewIsTold()
    {
        var filters = Filters();
        using var vm = new DrainByCategoryViewModel(new FakeReportAgent(), Period(), filters);
        var told = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => told.Add(e.PropertyName);

        filters.Categories.Single(c => c.Id == Food).IsChecked = true;

        Assert.Contains(nameof(ReportViewModelBase.EmptyText), told);
        Assert.Equal("No expenses match the filters.", vm.EmptyText);

        filters.ClearCommand.Execute(null);
        Assert.Equal("No expenses in this period.", vm.EmptyText);
    }

    [Fact]
    public async Task TheDaysOfAllTime_AreForgottenWhenTheFiltersChange()
    {
        var agent  = new FakeReportAgent { Days = new DaySpan(new DateOnly(2015, 1, 25), new DateOnly(2029, 12, 31)) };
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = Filters();
        using var vm = new DrainByCategoryViewModel(agent, period, filters);
        await vm.LoadAsync();
        Assert.Contains("–", vm.PeriodText);

        agent.Days = new DaySpan(new DateOnly(2020, 5, 1), new DateOnly(2020, 5, 1));
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        await vm.ReloadTask;

        Assert.DoesNotContain("–", vm.PeriodText);
        Assert.Contains("2020", vm.PeriodText);
    }

    // ── the window ──────────────────────────────────────────────────────────────────────

    private static async Task<(MainViewModel Vm, FakeReportAgent Agent, TestDatabase Db)> CreateAsync()
    {
        var db    = new TestDatabase();
        var agent = new FakeReportAgent();
        var vm    = db.CreateMainViewModel(reports: agent, time: new StillClock(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero)));
        await vm.LoadAsync();
        return (vm, agent, db);
    }

    [Fact]
    public async Task AnOpenedReport_OffersTheCategoriesOfTheDatabase()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        var parent = await db.AddCategoryAsync("Cars");
        await db.AddCategoryAsync("Fuel", parent.Id);
        await db.AddCategoryAsync("Food", isArchived: true);

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        Assert.Equal(["Cars", "Fuel", "Food"], report.Filters.Categories.Select(c => c.Name));
        Assert.True(report.Filters.Categories[2].IsArchived);
    }

    [Fact]
    public async Task TheChosenCategories_StayWhenAnotherReportIsOpened()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        var food = await db.AddCategoryAsync("Food");
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var first = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        first.Filters.Categories.Single(c => c.Id == food.Id).IsChecked = true;
        await first.ReloadTask;
        agent.Filters.Clear();

        await vm.OpenGainByPayerCommand.ExecuteAsync(null);

        var second = Assert.IsType<GainByPayerViewModel>(vm.CurrentPage);
        Assert.Same(first.Filters, second.Filters);
        Assert.Equal(new CategoryFilter([food.Id], includeNone: false), Assert.Single(agent.Filters).Categories);
        Assert.Equal("No income matches the filters.", second.EmptyText);
    }

    [Fact]
    public async Task EveryReport_ShareTheFiltersOfTheWindow()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var a = ((ReportViewModelBase)vm.CurrentPage!).Filters;
        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);
        var b = ((ReportViewModelBase)vm.CurrentPage!).Filters;
        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);
        var c = ((ReportViewModelBase)vm.CurrentPage!).Filters;
        await vm.OpenGainByPayerCommand.ExecuteAsync(null);
        var d = ((ReportViewModelBase)vm.CurrentPage!).Filters;

        Assert.Same(a, b);
        Assert.Same(a, c);
        Assert.Same(a, d);
    }

    [Fact]
    public async Task ACategoryThatIsGone_LeavesTheFilter_WhenTheCategoriesWindowCloses()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        var food = await db.AddCategoryAsync("Food");
        var cars = await db.AddCategoryAsync("Cars");
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        report.Filters.Categories.Single(c => c.Id == food.Id).IsChecked = true;
        report.Filters.Categories.Single(c => c.Id == cars.Id).IsChecked = true;
        await report.ReloadTask;
        agent.Filters.Clear();

        Assert.True((await db.Categories.DeleteAsync(food)).IsSuccess);
        await vm.OpenCategoriesCommand.ExecuteAsync(null);
        Assert.IsType<CategoryManagementViewModel>(vm.ActiveOverlay);
        ((CategoryManagementViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        await vm.ReportFiltersTask;
        await report.ReloadTask;

        Assert.Equal(["Cars"], report.Filters.Categories.Select(c => c.Name));
        Assert.Equal(new CategoryFilter([cars.Id], includeNone: false), Assert.Single(agent.Filters).Categories);
    }

    [Fact]
    public async Task ANewCategory_IsOfferedWhenTheCategoriesWindowCloses()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        Assert.Empty(report.Filters.Categories);

        await db.AddCategoryAsync("Travel");
        await vm.OpenCategoriesCommand.ExecuteAsync(null);
        ((CategoryManagementViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        await vm.ReportFiltersTask;

        Assert.Equal(["Travel"], report.Filters.Categories.Select(c => c.Name));
    }

    [Fact]
    public async Task TheCategoriesWindow_WithNoReportOpen_ClosesAsBefore()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;

        await vm.OpenCategoriesCommand.ExecuteAsync(null);
        ((CategoryManagementViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        await vm.ReportFiltersTask;

        Assert.Null(vm.ActiveOverlay);
        Assert.Empty(agent.Filters);
    }
}
