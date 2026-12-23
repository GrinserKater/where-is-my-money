using WhereIsMyMoney.Persistence.Repositories;
using WhereIsMyMoney.Core.Agents;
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

    // ── the accounts (#88) ──────────────────────────────────────────────────────────────

    private static readonly Guid Main = Guid.CreateVersion7();
    private static readonly Guid Cash = Guid.CreateVersion7();

    private static ReportFilters FiltersWithAccounts()
    {
        var filters = Filters();
        filters.LoadAccounts([new AccountChoice(Main, "Main", "EUR"), new AccountChoice(Cash, "Cash", "CHF")]);
        return filters;
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task EveryReportAsksTheAgentForTheChosenAccounts(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithAccounts();
        filters.Accounts.Single(a => a.Id == Cash).IsChecked = true;
        using var vm = create(agent, Period(), filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(new AccountFilter([Cash]), filter.Accounts);
        Assert.True(filter.Categories.IsEmpty);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task WithNoAccountChosen_EveryReportAsksForAllTheAccounts(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent = new FakeReportAgent();
        using var vm = create(agent, Period(), FiltersWithAccounts());

        await vm.LoadAsync();

        Assert.True(Assert.Single(agent.Filters).Accounts.IsEmpty);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task TheDaysOfTheFirstAndTheLastTransaction_AreAskedForTheChosenAccountsToo(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent  = new FakeReportAgent();
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = FiltersWithAccounts();
        filters.Accounts.Single(a => a.Id == Main).IsChecked = true;
        using var vm = create(agent, period, filters);

        await vm.LoadAsync();

        Assert.Equal(new AccountFilter([Main]), Assert.Single(agent.DaysFilters).Accounts);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task AChoiceOfAnAccount_LoadsTheOpenReportAgain(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithAccounts();
        using var vm = create(agent, Period(), filters);
        await vm.LoadAsync();

        filters.Accounts.Single(a => a.Id == Main).IsChecked = true;
        await vm.ReloadTask;

        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new AccountFilter([Main]), agent.Filters[1].Accounts);
    }

    [Fact]
    public async Task TheAccountsCategoriesAndPeriod_AreAskedForTogether()
    {
        var agent   = new FakeReportAgent();
        var period  = Period();
        period.Kind = ReportPeriodKind.LastMonth;
        var filters = FiltersWithAccounts();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.Accounts.Single(a => a.Id == Cash).IsChecked   = true;
        using var vm = new DrainByPlaceViewModel(agent, period, filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(ReportPeriod.LastMonth, filter.Period);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), filter.Categories);
        Assert.Equal(new AccountFilter([Cash]), filter.Accounts);
    }

    [Fact]
    public void WithOnlyAnAccountChosen_TheEmptyReportSaysNothingMatches()
    {
        var filters = FiltersWithAccounts();
        filters.Accounts.Single(a => a.Id == Main).IsChecked = true;

        using var drain = new DrainByCategoryViewModel(new FakeReportAgent(), Period(), filters);
        using var gain  = new GainByPayerViewModel(new FakeReportAgent(), Period(), filters);

        Assert.Equal("No expenses match the filters.", drain.EmptyText);
        Assert.Equal("No income matches the filters.", gain.EmptyText);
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

    // ── the accounts of the window (#88) ────────────────────────────────────────────────

    [Fact]
    public async Task AnOpenedReport_OffersTheAccountsOfTheSidebar_WithTheirMarks()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        var savings = vm.Groups.SelectMany(g => g.Accounts).Single(a => a.Id == db.SecondAccountId);
        await vm.HideAccountCommand.ExecuteAsync(savings);

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        Assert.Equal(["Main", "Savings"], report.Filters.Accounts.Select(a => a.Name));
        Assert.Equal(["EUR", "EUR"], report.Filters.Accounts.Select(a => a.CurrencyCode));
        Assert.Null(report.Filters.Accounts[0].Mark);
        Assert.Equal("hidden", report.Filters.Accounts[1].Mark);
    }

    [Fact]
    public async Task AnArchivedAccount_IsOfferedWithTheMarkArchived()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        var savings = vm.Groups.SelectMany(g => g.Accounts).Single(a => a.Id == db.SecondAccountId);
        await vm.ArchiveAccountCommand.ExecuteAsync(savings);

        await vm.OpenGainByPayerCommand.ExecuteAsync(null);

        var report = Assert.IsType<GainByPayerViewModel>(vm.CurrentPage);
        Assert.Equal("archived", report.Filters.Accounts.Single(a => a.Id == db.SecondAccountId).Mark);
        Assert.Equal("Main", report.Filters.Accounts[0].Name);   // the sidebar puts the archived ones last
    }

    [Fact]
    public async Task TheChosenAccounts_StayWhenAnotherReportIsOpened()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var first = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        first.Filters.Accounts.Single(a => a.Id == db.AccountId).IsChecked = true;
        await first.ReloadTask;
        agent.Filters.Clear();

        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);

        var second = Assert.IsType<GainByCategoryViewModel>(vm.CurrentPage);
        Assert.Same(first.Filters, second.Filters);
        Assert.Equal(new AccountFilter([db.AccountId]), Assert.Single(agent.Filters).Accounts);
    }

    [Fact]
    public async Task AnAccountThatIsDeleted_LeavesTheFilter_AndTheOpenReportLoadsAgain()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByPlaceViewModel>(vm.CurrentPage);
        report.Filters.Accounts.Single(a => a.Id == db.AccountId).IsChecked       = true;
        report.Filters.Accounts.Single(a => a.Id == db.SecondAccountId).IsChecked = true;
        await report.ReloadTask;
        agent.Filters.Clear();

        var accounts = new AccountAgent(new AccountRepository(db.Context));
        var account  = (await accounts.FetchAccountByIdAsync(db.AccountId)).Value!;
        Assert.True((await accounts.DeleteAccountAsync(account)).IsSuccess);
        await vm.LoadAsync();
        await report.ReloadTask;

        Assert.Equal(["Savings"], report.Filters.Accounts.Select(a => a.Name));
        Assert.Equal(new AccountFilter([db.SecondAccountId]), report.Filters.ChosenAccounts);
        Assert.Equal(new AccountFilter([db.SecondAccountId]), agent.Filters.Last().Accounts);
    }

    [Fact]
    public async Task EveryAccount_IsOfferedWithItsOwnCurrency()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        db.Context.AddRange(
            new WhereIsMyMoney.Persistence.Entities.CurrencyEntity { Code = "CHF", Name = "Franc", Symbol = "CHF" },
            new WhereIsMyMoney.Persistence.Entities.AccountEntity { Id = Guid.CreateVersion7(), Name = "Cash", CurrencyCode = "CHF", InitialBalance = 0m, SortOrder = 2 });
        db.Context.SaveChanges();
        db.Context.ChangeTracker.Clear();
        await vm.LoadAsync();

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        Assert.Equal("CHF", report.Filters.Accounts.Single(a => a.Name == "Cash").CurrencyCode);
        Assert.Equal("EUR", report.Filters.Accounts.Single(a => a.Name == "Main").CurrencyCode);
    }

    [Fact]
    public async Task ARenamedAccount_ShowsItsNewNameInTheFilters()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);

        var accounts = new AccountAgent(new AccountRepository(db.Context));
        var account  = (await accounts.FetchAccountByIdAsync(db.AccountId)).Value!;
        Assert.True((await accounts.UpdateAccountAsync(account with { Name = "Current" })).IsSuccess);
        await vm.LoadAsync();

        Assert.Contains("Current", report.Filters.Accounts.Select(a => a.Name));
        Assert.DoesNotContain("Main", report.Filters.Accounts.Select(a => a.Name));
    }

    // ── the tags (#89) ──────────────────────────────────────────────────────────────────

    private static readonly Guid Holiday = Guid.CreateVersion7();
    private static readonly Guid Work    = Guid.CreateVersion7();

    private static ReportFilters FiltersWithTags()
    {
        var filters = Filters();
        filters.LoadTags([new Tag { Id = Holiday, Name = "holiday" }, new Tag { Id = Work, Name = "work" }]);
        return filters;
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task EveryReportAsksTheAgentForTheChosenTags_AndForTheMatch(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithTags();
        filters.Tags.Single(t => t.Id == Holiday).IsChecked = true;
        filters.Tags.Single(t => t.Id == Work).IsChecked    = true;
        filters.MatchAllTagsCommand.Execute(null);
        using var vm = create(agent, Period(), filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(new TagFilter([Holiday, Work], TagMatch.All), filter.Tags);
        Assert.True(filter.Categories.IsEmpty);
        Assert.True(filter.Accounts.IsEmpty);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task WithNoTagChosen_EveryReportAsksForAllTheTransactions_WhateverTheMatchIs(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithTags();
        filters.MatchAllTagsCommand.Execute(null);
        using var vm = create(agent, Period(), filters);

        await vm.LoadAsync();

        Assert.True(Assert.Single(agent.Filters).Tags.IsEmpty);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task TheDaysOfTheFirstAndTheLastTransaction_AreAskedForTheChosenTagsToo(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent  = new FakeReportAgent();
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = FiltersWithTags();
        filters.Tags.Single(t => t.Id == Work).IsChecked = true;
        using var vm = create(agent, period, filters);

        await vm.LoadAsync();

        Assert.Equal(new TagFilter([Work]), Assert.Single(agent.DaysFilters).Tags);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task AChoiceOfATag_LoadsTheOpenReportAgain(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithTags();
        using var vm = create(agent, Period(), filters);
        await vm.LoadAsync();

        filters.Tags.Single(t => t.Id == Holiday).IsChecked = true;
        await vm.ReloadTask;

        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new TagFilter([Holiday]), agent.Filters[1].Tags);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task AChangeOfTheMatch_LoadsTheOpenReportAgain_OnlyWhenTagsAreChosen(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithTags();
        using var vm = create(agent, Period(), filters);
        await vm.LoadAsync();

        filters.MatchAllTagsCommand.Execute(null);   // no tag chosen: nothing to load
        await vm.ReloadTask;
        Assert.Single(agent.Filters);

        filters.Tags.Single(t => t.Id == Holiday).IsChecked = true;
        await vm.ReloadTask;
        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new TagFilter([Holiday], TagMatch.All), agent.Filters[1].Tags);

        filters.MatchAnyTagsCommand.Execute(null);
        await vm.ReloadTask;
        Assert.Equal(3, agent.Filters.Count);
        Assert.Equal(new TagFilter([Holiday], TagMatch.Any), agent.Filters[2].Tags);
    }

    [Fact]
    public async Task TheTagsTheCategoriesTheAccountsAndThePeriod_AreAskedForTogether()
    {
        var agent   = new FakeReportAgent();
        var period  = Period();
        period.Kind = ReportPeriodKind.LastMonth;
        var filters = FiltersWithTags();
        filters.LoadAccounts([new AccountChoice(Main, "Main", "EUR")]);
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.Accounts.Single(a => a.Id == Main).IsChecked   = true;
        filters.Tags.Single(t => t.Id == Work).IsChecked       = true;
        using var vm = new DrainByPlaceViewModel(agent, period, filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), filter.Categories);
        Assert.Equal(new AccountFilter([Main]), filter.Accounts);
        Assert.Equal(new TagFilter([Work]), filter.Tags);
        Assert.Equal(ReportPeriod.LastMonth, filter.Period);
    }

    [Fact]
    public void WhenOnlyATagIsChosen_TheEmptyReportSaysThatNothingMatchesTheFilters()
    {
        var filters = FiltersWithTags();
        using var vm = new GainByPayerViewModel(new FakeReportAgent(), Period(), filters);
        Assert.Equal("No income in this period.", vm.EmptyText);

        filters.Tags.Single(t => t.Id == Work).IsChecked = true;

        Assert.Equal("No income matches the filters.", vm.EmptyText);
    }

    [Fact]
    public async Task TheDaysOfAllTime_AreForgottenWhenTheTagsChange()
    {
        var agent  = new FakeReportAgent { Days = new DaySpan(new DateOnly(2015, 1, 25), new DateOnly(2029, 12, 31)) };
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = FiltersWithTags();
        using var vm = new DrainByCategoryViewModel(agent, period, filters);
        await vm.LoadAsync();
        Assert.Contains("–", vm.PeriodText);

        agent.Days = new DaySpan(new DateOnly(2020, 5, 1), new DateOnly(2020, 5, 1));
        filters.Tags.Single(t => t.Id == Work).IsChecked = true;
        await vm.ReloadTask;

        Assert.DoesNotContain("–", vm.PeriodText);
        Assert.Contains("2020", vm.PeriodText);
    }

    // ── the tags of the window (#89) ────────────────────────────────────────────────────

    [Fact]
    public async Task AnOpenedReport_OffersTheTagsOfTheDatabase_ByName_WithTheArchivedOnesMarked()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        await db.AddTagAsync("work");
        await db.AddTagAsync("Holiday");
        await db.AddTagAsync("gift", isArchived: true);

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        Assert.Equal(["gift", "Holiday", "work"], report.Filters.Tags.Select(t => t.Name));
        Assert.True(report.Filters.Tags[0].IsArchived);
        Assert.False(report.Filters.Tags[1].IsArchived);
    }

    [Fact]
    public async Task TheChosenTagsAndTheMatch_StayWhenAnotherReportIsOpened()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        var holiday = await db.AddTagAsync("holiday");
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var first = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        first.Filters.Tags.Single(t => t.Id == holiday.Id).IsChecked = true;
        await first.ReloadTask;
        first.Filters.MatchAllTagsCommand.Execute(null);
        await first.ReloadTask;
        agent.Filters.Clear();

        await vm.OpenGainByPayerCommand.ExecuteAsync(null);

        var second = Assert.IsType<GainByPayerViewModel>(vm.CurrentPage);
        Assert.Same(first.Filters, second.Filters);
        Assert.Equal(new TagFilter([holiday.Id], TagMatch.All), Assert.Single(agent.Filters).Tags);
        Assert.Equal("No income matches the filters.", second.EmptyText);
    }

    [Fact]
    public async Task ATagThatIsDeleted_LeavesTheFilter_WhenTheTagsWindowCloses_AndTheOpenReportLoadsAgain()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        var holiday = await db.AddTagAsync("holiday");
        var work    = await db.AddTagAsync("work");
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        report.Filters.Tags.Single(t => t.Id == holiday.Id).IsChecked = true;
        report.Filters.Tags.Single(t => t.Id == work.Id).IsChecked    = true;
        await report.ReloadTask;
        agent.Filters.Clear();

        Assert.True((await db.Tags.DeleteAsync(holiday)).IsSuccess);
        await vm.OpenTagsCommand.ExecuteAsync(null);
        Assert.IsType<TagManagementViewModel>(vm.ActiveOverlay);
        ((TagManagementViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        await vm.ReportFiltersTask;
        await report.ReloadTask;

        Assert.Equal(["work"], report.Filters.Tags.Select(t => t.Name));
        Assert.Equal(new TagFilter([work.Id]), report.Filters.ChosenTags);
        Assert.Equal(new TagFilter([work.Id]), agent.Filters.Last().Tags);
    }

    [Fact]
    public async Task ANewTag_IsOfferedWhenTheTagsWindowCloses()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        Assert.Empty(report.Filters.Tags);

        await db.AddTagAsync("travel");
        await vm.OpenTagsCommand.ExecuteAsync(null);
        ((TagManagementViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        await vm.ReportFiltersTask;

        Assert.Equal(["travel"], report.Filters.Tags.Select(t => t.Name));
    }

    [Fact]
    public async Task TheTagsWindow_WithNoReportOpen_ClosesAsBefore()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;

        await vm.OpenTagsCommand.ExecuteAsync(null);
        ((TagManagementViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        await vm.ReportFiltersTask;

        Assert.Null(vm.ActiveOverlay);
        Assert.Empty(agent.Filters);
    }

    [Fact]
    public async Task TheCategoriesWindowClosing_StillOffersTheTags_AndTheTagsWindowClosing_StillOffersTheCategories()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);

        await db.AddTagAsync("travel");
        await vm.OpenCategoriesCommand.ExecuteAsync(null);
        ((CategoryManagementViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        await vm.ReportFiltersTask;
        Assert.Equal(["travel"], report.Filters.Tags.Select(t => t.Name));

        await db.AddCategoryAsync("Food");
        await vm.OpenTagsCommand.ExecuteAsync(null);
        ((TagManagementViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        await vm.ReportFiltersTask;
        Assert.Equal(["Food"], report.Filters.Categories.Select(c => c.Name));
    }

    // ── the currencies (#111) ───────────────────────────────────────────────────────────

    private static ReportFilters FiltersWithCurrencies()
    {
        var filters = Filters();
        filters.LoadCurrencies([new CurrencyChoice("EUR", "Euro"), new CurrencyChoice("CHF", "Franc")]);
        return filters;
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task EveryReportAsksTheAgentForTheChosenCurrencies(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithCurrencies();
        filters.Currencies.Single(c => c.Code == "CHF").IsChecked = true;
        using var vm = create(agent, Period(), filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(new CurrencyFilter(["CHF"]), filter.Currencies);
        Assert.True(filter.Categories.IsEmpty);
        Assert.True(filter.Accounts.IsEmpty);
        Assert.True(filter.Tags.IsEmpty);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task WithNoCurrencyChosen_EveryReportAsksForAllTheCurrencies(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent = new FakeReportAgent();
        using var vm = create(agent, Period(), FiltersWithCurrencies());

        await vm.LoadAsync();

        Assert.True(Assert.Single(agent.Filters).Currencies.IsEmpty);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task TheDaysOfTheFirstAndTheLastTransaction_AreAskedForTheChosenCurrenciesToo(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent  = new FakeReportAgent();
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = FiltersWithCurrencies();
        filters.Currencies.Single(c => c.Code == "EUR").IsChecked = true;
        using var vm = create(agent, period, filters);

        await vm.LoadAsync();

        Assert.Equal(new CurrencyFilter(["EUR"]), Assert.Single(agent.DaysFilters).Currencies);
    }

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task AChoiceOfACurrency_LoadsTheOpenReportAgain(Func<IReportAgent, ReportPeriodSelection, ReportFilters, ReportViewModelBase> create)
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithCurrencies();
        using var vm = create(agent, Period(), filters);
        await vm.LoadAsync();

        filters.Currencies.Single(c => c.Code == "EUR").IsChecked = true;
        await vm.ReloadTask;

        Assert.Equal(2, agent.Filters.Count);
        Assert.Equal(new CurrencyFilter(["EUR"]), agent.Filters[1].Currencies);
    }

    [Fact]
    public async Task DrainVsGain_AsksTheAgentForTheChosenCurrencies_AndForTheDays()
    {
        var agent  = new FakeReportAgent();
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = FiltersWithCurrencies();
        filters.Currencies.Single(c => c.Code == "CHF").IsChecked = true;
        using var vm = new DrainVsGainViewModel(agent, period, filters);

        await vm.LoadAsync();

        Assert.Equal(new CurrencyFilter(["CHF"]), Assert.Single(agent.BalanceFilters).Currencies);
        Assert.Equal(new CurrencyFilter(["CHF"]), Assert.Single(agent.BalanceDaysFilters).Currencies);

        filters.Currencies.Single(c => c.Code == "EUR").IsChecked = true;
        await vm.ReloadTask;

        Assert.Equal(new CurrencyFilter(["CHF", "EUR"]), agent.BalanceFilters[1].Currencies);
    }

    [Fact]
    public async Task TheCurrenciesTogetherWithTheOtherFilters_AreAskedForTogether()
    {
        var agent   = new FakeReportAgent();
        var filters = FiltersWithCurrencies();
        filters.Categories.Single(c => c.Id == Food).IsChecked = true;
        filters.Currencies.Single(c => c.Code == "EUR").IsChecked = true;
        using var vm = new DrainByPlaceViewModel(agent, Period(), filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.Filters);
        Assert.Equal(new CategoryFilter([Food], includeNone: false), filter.Categories);
        Assert.Equal(new CurrencyFilter(["EUR"]), filter.Currencies);
    }

    [Fact]
    public void WhenOnlyACurrencyIsChosen_TheEmptyReportSaysThatNothingMatchesTheFilters()
    {
        var filters = FiltersWithCurrencies();
        using var vm = new GainByPayerViewModel(new FakeReportAgent(), Period(), filters);
        Assert.Equal("No income in this period.", vm.EmptyText);

        filters.Currencies.Single(c => c.Code == "EUR").IsChecked = true;

        Assert.Equal("No income matches the filters.", vm.EmptyText);
    }

    // ── the currencies of the window (#111) ─────────────────────────────────────────────

    private static async Task AddAccountAsync(TestDatabase db, string code, string name, int order, bool hidden = false, bool archived = false)
    {
        if (!db.Context.Set<WhereIsMyMoney.Persistence.Entities.CurrencyEntity>().Any(c => c.Code == code))
            db.Context.Add(new WhereIsMyMoney.Persistence.Entities.CurrencyEntity { Code = code, Name = $"{code} name", Symbol = code });
        db.Context.Add(new WhereIsMyMoney.Persistence.Entities.AccountEntity
        {
            Id = Guid.CreateVersion7(), Name = name, CurrencyCode = code, InitialBalance = 0m, SortOrder = order, IsHidden = hidden, IsArchived = archived,
        });
        await db.Context.SaveChangesAsync();
        db.Context.ChangeTracker.Clear();
    }

    [Fact]
    public async Task AnOpenedReport_OffersTheCurrenciesOfTheAccounts_WithTheirNames()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        await AddAccountAsync(db, "CHF", "Franc", 5);
        await vm.LoadAsync();

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        Assert.Equal(["CHF", "EUR"], report.Filters.Currencies.Select(c => c.Code));
        Assert.Equal("CHF · CHF name", report.Filters.Currencies[0].Display);
        Assert.Equal("EUR · Euro", report.Filters.Currencies[1].Display);
    }

    [Fact]
    public async Task TheCurrenciesOfHiddenAndArchivedAccounts_AreOfferedToo()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        await AddAccountAsync(db, "CHF", "Franc", 5, hidden: true);
        await AddAccountAsync(db, "PLN", "Zloty", 6, archived: true);
        await vm.LoadAsync();

        await vm.OpenGainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<GainByCategoryViewModel>(vm.CurrentPage);
        Assert.Equal(["CHF", "EUR", "PLN"], report.Filters.Currencies.Select(c => c.Code));
    }

    [Fact]
    public async Task ACurrencyThatNoAccountHas_IsNotOffered()
    {
        var (vm, _, db) = await CreateAsync();
        using var _ = db;
        db.Context.Add(new WhereIsMyMoney.Persistence.Entities.CurrencyEntity { Code = "JPY", Name = "Yen", Symbol = "¥" });
        await db.Context.SaveChangesAsync();
        db.Context.ChangeTracker.Clear();
        await vm.LoadAsync();

        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);

        var report = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        Assert.Equal(["EUR"], report.Filters.Currencies.Select(c => c.Code));
    }

    [Fact]
    public async Task TheChosenCurrencies_StayWhenAnotherReportIsOpened()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        await vm.OpenDrainByCategoryCommand.ExecuteAsync(null);
        var first = Assert.IsType<DrainByCategoryViewModel>(vm.CurrentPage);
        first.Filters.Currencies.Single(c => c.Code == "EUR").IsChecked = true;
        await first.ReloadTask;
        agent.Filters.Clear();

        await vm.OpenDrainVsGainCommand.ExecuteAsync(null);

        var second = Assert.IsType<DrainVsGainViewModel>(vm.CurrentPage);
        Assert.Same(first.Filters, second.Filters);
        Assert.Equal(new CurrencyFilter(["EUR"]), Assert.Single(agent.BalanceFilters).Currencies);
    }

    [Fact]
    public async Task ACurrencyThatNoAccountHasAnyMore_LeavesTheFilter_AndTheOpenReportLoadsAgain()
    {
        var (vm, agent, db) = await CreateAsync();
        using var _ = db;
        await AddAccountAsync(db, "CHF", "Franc", 5);
        await vm.LoadAsync();
        await vm.OpenDrainByPlaceCommand.ExecuteAsync(null);
        var report = Assert.IsType<DrainByPlaceViewModel>(vm.CurrentPage);
        report.Filters.Currencies.Single(c => c.Code == "CHF").IsChecked = true;
        await report.ReloadTask;
        agent.Filters.Clear();

        var chf = db.Context.Set<WhereIsMyMoney.Persistence.Entities.AccountEntity>().Single(a => a.CurrencyCode == "CHF");
        var accounts = new AccountAgent(new AccountRepository(db.Context));
        var account  = (await accounts.FetchAccountByIdAsync(chf.Id)).Value!;
        Assert.True((await accounts.DeleteAccountAsync(account)).IsSuccess);
        await vm.LoadAsync();
        await report.ReloadTask;

        Assert.Equal(["EUR"], report.Filters.Currencies.Select(c => c.Code));
        Assert.True(report.Filters.ChosenCurrencies.IsEmpty);
        Assert.True(agent.Filters.Last().Currencies.IsEmpty);
    }
}
