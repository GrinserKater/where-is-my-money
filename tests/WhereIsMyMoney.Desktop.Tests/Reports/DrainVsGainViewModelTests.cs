using System.Globalization;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report "Drain vs Gain" (#96): what it shows per currency, what it asks the agent for, what it says when empty or failed.</summary>
public class DrainVsGainViewModelTests
{
    private static BalanceFacet Card(string code, decimal spent, decimal received) =>
        new() { CurrencyCode = code, Spent = spent, Received = received };

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    private static ReportPeriodSelection Period() =>
        new(new StillClock(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero)));

    // ── what it is ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheReportIsCalledDrainVsGain()
    {
        using var vm = new DrainVsGainViewModel(new FakeReportAgent());

        Assert.Equal("Drain vs Gain", vm.Title);
        Assert.IsAssignableFrom<ReportViewModelBase>(vm);
        Assert.IsNotAssignableFrom<CurrencyReportViewModelBase>(vm);
    }

    [Fact]
    public void BeforeTheFirstLoad_NothingIsShown_NotEvenThatTheReportIsEmpty()
    {
        using var vm = new DrainVsGainViewModel(new FakeReportAgent());

        Assert.False(vm.IsLoaded);
        Assert.False(vm.IsEmpty);
        Assert.Empty(vm.Balances);
        Assert.Null(vm.Error);
    }

    // ── the cards ───────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EveryCurrency_GetsACard_InTheOrderOfTheAgent()
    {
        var agent = new FakeReportAgent { Balances = [Card("CHF", 40m, 60m), Card("EUR", 10m, 5m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        Assert.Equal(["CHF", "EUR"], vm.Balances.Select(b => b.CurrencyCode));
        Assert.True(vm.IsLoaded);
        Assert.False(vm.IsEmpty);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task ACard_ShowsWhatWasSpentAndWhatWasReceived_AsMoney()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 1234.5m, 99.999m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        var card = Assert.Single(vm.Balances);
        Assert.Equal(Money(1234.5m),  card.SpentDisplay);
        Assert.Equal(Money(99.999m),  card.ReceivedDisplay);
    }

    [Fact]
    public async Task TheDifference_HasAPlusWhenMoreCameInThanWentOut()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 30m, 100m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        var card = Assert.Single(vm.Balances);
        Assert.Equal("+" + Money(70m), card.DifferenceDisplay);
        Assert.True(card.IsDifferencePositive);
        Assert.False(card.IsDifferenceNegative);
    }

    [Fact]
    public async Task TheDifference_HasAMinusWhenMoreWentOutThanCameIn()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 100m, 30m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        var card = Assert.Single(vm.Balances);
        Assert.Equal("−" + Money(70m), card.DifferenceDisplay);   // the minus sign, not a hyphen
        Assert.False(card.IsDifferencePositive);
        Assert.True(card.IsDifferenceNegative);
    }

    [Fact]
    public async Task TheDifference_HasNoSign_WhenTheTwoAreEqual()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 50m, 50m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        var card = Assert.Single(vm.Balances);
        Assert.Equal(Money(0m), card.DifferenceDisplay);
        Assert.False(card.IsDifferencePositive);
        Assert.False(card.IsDifferenceNegative);
    }

    [Fact]
    public async Task TheDifference_IsNotRoundedBeforeItIsSigned()
    {
        // 0.004 less is 0.00 when shown, but it is still less: it is a minus, not a zero
        var agent = new FakeReportAgent { Balances = [Card("EUR", 10.004m, 10m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        var card = Assert.Single(vm.Balances);
        Assert.True(card.IsDifferenceNegative);
        Assert.StartsWith("−", card.DifferenceDisplay);
    }

    [Fact]
    public async Task TheBars_ShareOneScale_TheLargerOfTheTwoFillsTheBar()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 200m, 50m), Card("CHF", 10m, 40m), Card("PLN", 7m, 7m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        var eur = vm.Balances[0];
        Assert.Equal(1.0,  eur.SpentShare,    6);
        Assert.Equal(0.25, eur.ReceivedShare, 6);
        var chf = vm.Balances[1];
        Assert.Equal(0.25, chf.SpentShare,    6);
        Assert.Equal(1.0,  chf.ReceivedShare, 6);
        var pln = vm.Balances[2];
        Assert.Equal(1.0, pln.SpentShare,    6);
        Assert.Equal(1.0, pln.ReceivedShare, 6);
    }

    [Fact]
    public async Task ASideWithNothing_HasAnEmptyBar()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 10m, 0m), Card("CHF", 0m, 10m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        Assert.Equal(1.0, vm.Balances[0].SpentShare, 6);
        Assert.Equal(0.0, vm.Balances[0].ReceivedShare, 6);
        Assert.Equal(0.0, vm.Balances[1].SpentShare, 6);
        Assert.Equal(1.0, vm.Balances[1].ReceivedShare, 6);
    }

    [Fact]
    public async Task ACardWithNothingOnEitherSide_HasTwoEmptyBars_AndNoDifference()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 0m, 0m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());

        await vm.LoadAsync();

        var card = Assert.Single(vm.Balances);
        Assert.Equal(0.0, card.SpentShare, 6);
        Assert.Equal(0.0, card.ReceivedShare, 6);
        Assert.Equal(Money(0m), card.DifferenceDisplay);
    }

    [Fact]
    public async Task ALoadAgain_ReplacesTheCards()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 1m, 2m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());
        await vm.LoadAsync();

        agent.Balances = [Card("CHF", 3m, 4m), Card("PLN", 5m, 6m)];
        await vm.LoadAsync();

        Assert.Equal(["CHF", "PLN"], vm.Balances.Select(b => b.CurrencyCode));
    }

    // ── nothing to compare, and a failure ───────────────────────────────────────────────

    [Fact]
    public async Task WithNoCards_TheReportIsEmpty_AndTheViewIsTold()
    {
        using var vm = new DrainVsGainViewModel(new FakeReportAgent(), Period());
        var told = new List<string?>();
        vm.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        await vm.LoadAsync();

        Assert.True(vm.IsLoaded);
        Assert.True(vm.IsEmpty);
        Assert.Contains(nameof(DrainVsGainViewModel.IsEmpty), told);
    }

    [Fact]
    public async Task TheEmptyReport_SaysWhatThereIsNotInThePeriod_OrYet_OrWithTheFilters()
    {
        var filters = new ReportFilters();
        filters.Load([new WhereIsMyMoney.Core.Models.Category { Id = Guid.CreateVersion7(), Name = "Food" }]);
        var period = Period();
        using var vm = new DrainVsGainViewModel(new FakeReportAgent(), period, filters);

        Assert.Equal("No expenses or income in this period.", vm.EmptyText);

        period.Kind = ReportPeriodKind.AllTime;
        Assert.Equal("No expenses or income yet.", vm.EmptyText);

        filters.Categories.Single().IsChecked = true;
        Assert.Equal("No expenses or income match the filters.", vm.EmptyText);
    }

    [Fact]
    public async Task WhenTheLoadFails_TheErrorIsSaid_AndNoCardIsShown()
    {
        var agent = new FakeReportAgent { Balances = [Card("EUR", 1m, 2m)] };
        using var vm = new DrainVsGainViewModel(agent, Period());
        await vm.LoadAsync();

        agent.FailBalances = true;
        await vm.LoadAsync();

        Assert.Equal("Failed to load the report. Please try again.", vm.Error);
        Assert.Empty(vm.Balances);
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task TheErrorGoes_WhenTheNextLoadWorks()
    {
        var agent = new FakeReportAgent { FailBalances = true };
        using var vm = new DrainVsGainViewModel(agent, Period());
        await vm.LoadAsync();
        Assert.NotNull(vm.Error);

        agent.FailBalances = false;
        agent.Balances     = [Card("EUR", 1m, 2m)];
        await vm.LoadAsync();

        Assert.Null(vm.Error);
        Assert.Single(vm.Balances);
    }

    // ── the period, the filters, the days ───────────────────────────────────────────────

    [Fact]
    public async Task TheReportAsksTheAgentForThePeriodAndAllTheFilters()
    {
        var food = Guid.CreateVersion7();
        var main = Guid.CreateVersion7();
        var work = Guid.CreateVersion7();
        var filters = new ReportFilters();
        filters.Load([new WhereIsMyMoney.Core.Models.Category { Id = food, Name = "Food" }]);
        filters.LoadAccounts([new AccountChoice(main, "Main", "EUR")]);
        filters.LoadTags([new WhereIsMyMoney.Core.Models.Tag { Id = work, Name = "work" }]);
        filters.Categories.Single().IsChecked = true;
        filters.Accounts.Single().IsChecked   = true;
        filters.Tags.Single().IsChecked       = true;
        var period = Period();
        period.Kind = ReportPeriodKind.LastMonth;
        var agent = new FakeReportAgent();
        using var vm = new DrainVsGainViewModel(agent, period, filters);

        await vm.LoadAsync();

        var filter = Assert.Single(agent.BalanceFilters);
        Assert.Equal(ReportPeriod.LastMonth, filter.Period);
        Assert.Equal(new CategoryFilter([food], includeNone: false), filter.Categories);
        Assert.Equal(new AccountFilter([main]), filter.Accounts);
        Assert.Equal(new TagFilter([work]), filter.Tags);
    }

    [Fact]
    public async Task AChangeOfThePeriod_LoadsTheReportAgain()
    {
        var agent  = new FakeReportAgent();
        var period = Period();
        using var vm = new DrainVsGainViewModel(agent, period);
        await vm.LoadAsync();

        period.Kind = ReportPeriodKind.LastMonth;
        await vm.ReloadTask;

        Assert.Equal(2, agent.BalanceFilters.Count);
        Assert.Equal(ReportPeriod.LastMonth, agent.BalanceFilters[1].Period);
    }

    [Fact]
    public async Task AChangeOfTheFilters_LoadsTheReportAgain()
    {
        var agent   = new FakeReportAgent();
        var filters = new ReportFilters();
        filters.LoadTags([new WhereIsMyMoney.Core.Models.Tag { Id = Guid.CreateVersion7(), Name = "work" }]);
        using var vm = new DrainVsGainViewModel(agent, Period(), filters);
        await vm.LoadAsync();

        filters.Tags.Single().IsChecked = true;
        await vm.ReloadTask;

        Assert.Equal(2, agent.BalanceFilters.Count);
        Assert.False(agent.BalanceFilters[1].Tags.IsEmpty);
    }

    [Fact]
    public async Task AClosedReport_NoLongerLoadsWhenTheFiltersChange()
    {
        var agent   = new FakeReportAgent();
        var period  = Period();
        var filters = new ReportFilters();
        filters.LoadTags([new WhereIsMyMoney.Core.Models.Tag { Id = Guid.CreateVersion7(), Name = "work" }]);
        var vm = new DrainVsGainViewModel(agent, period, filters);
        await vm.LoadAsync();

        vm.Dispose();
        filters.Tags.Single().IsChecked = true;
        period.Kind = ReportPeriodKind.LastMonth;

        Assert.Single(agent.BalanceFilters);
    }

    [Fact]
    public async Task TheDays_AreAskedForOnlyWhenThePeriodHasNoLimit_AndShownInThePeriodText()
    {
        var agent  = new FakeReportAgent { BalanceDays = new DaySpan(new DateOnly(2015, 1, 25), new DateOnly(2029, 12, 31)) };
        var period = Period();
        using var vm = new DrainVsGainViewModel(agent, period);

        await vm.LoadAsync();
        Assert.Empty(agent.BalanceDaysFilters);
        Assert.Equal(period.Description, vm.PeriodText);

        period.Kind = ReportPeriodKind.AllTime;
        await vm.ReloadTask;

        Assert.Single(agent.BalanceDaysFilters);
        Assert.Equal(ReportPeriod.AllTime, agent.BalanceDaysFilters[0].Period);
        Assert.Contains("25 Jan 2015", vm.PeriodText);
        Assert.Contains("31 Dec 2029", vm.PeriodText);
    }

    [Fact]
    public async Task TheDays_AreAskedForTheFiltersToo()
    {
        var agent  = new FakeReportAgent { BalanceDays = new DaySpan(new DateOnly(2020, 5, 1), new DateOnly(2020, 5, 1)) };
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        var filters = new ReportFilters();
        filters.LoadTags([new WhereIsMyMoney.Core.Models.Tag { Id = Guid.CreateVersion7(), Name = "work" }]);
        filters.Tags.Single().IsChecked = true;
        using var vm = new DrainVsGainViewModel(agent, period, filters);

        await vm.LoadAsync();

        Assert.False(Assert.Single(agent.BalanceDaysFilters).Tags.IsEmpty);
    }

    [Fact]
    public async Task WhenTheDaysCannotBeRead_TheReportGoesWithoutThem()
    {
        var agent  = new FakeReportAgent { Balances = [Card("EUR", 1m, 2m)], FailDays = true };
        var period = Period();
        period.Kind = ReportPeriodKind.AllTime;
        using var vm = new DrainVsGainViewModel(agent, period);

        await vm.LoadAsync();

        Assert.Null(vm.Error);
        Assert.Single(vm.Balances);
        Assert.Equal(period.Description, vm.PeriodText);
    }
}
