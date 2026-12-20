using System.Globalization;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report "Gain · By payer" (#94): the income from each counterparty, a tile per currency.</summary>
public class GainByPayerViewModelTests
{
    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    [Fact]
    public void TheReportIsCalledGainByPayer() =>
        Assert.Equal("Gain · By payer", new GainByPayerViewModel(new FakeReportAgent()).Title);

    [Fact]
    public void AnEmptyReportOfIncome_SaysThereIsNoIncomeYet() =>
        Assert.Equal("No income in this period.", new GainByPayerViewModel(new FakeReportAgent()).EmptyText);

    [Fact]
    public void TheReportHasNoCheckboxOfSubcategories() =>
        Assert.IsNotAssignableFrom<CategoryReportViewModelBase>(new GainByPayerViewModel(new FakeReportAgent()));

    [Fact]
    public async Task LoadingAsksForTheIncomeByCounterparty_NotForAnythingElse()
    {
        var agent = new FakeReportAgent();
        var vm    = new GainByPayerViewModel(agent);

        await vm.LoadAsync();

        Assert.Equal(1, agent.GainCounterpartyCalls);
        Assert.Equal(0, agent.CounterpartyCalls);
        Assert.Empty(agent.Calls);
        Assert.Empty(agent.GainCalls);
    }

    [Fact]
    public async Task EachCurrencyHasATileWithThePayersAndTheirFigures()
    {
        var vm = new GainByPayerViewModel(new FakeReportAgent { Spending = [DrainByPlaceViewModelTests.Eur(), DrainByPlaceViewModelTests.Chf()] });

        await vm.LoadAsync();

        Assert.Equal(["EUR", "CHF"], vm.Currencies.Select(c => c.CurrencyCode).ToArray());
        Assert.Equal([Money(1500m), Money(40m)], vm.Currencies.Select(c => c.TotalDisplay).ToArray());
        Assert.Equal(["Lidl", "No payee"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());
        Assert.Equal([Money(1000m), Money(500m)], vm.Currencies[0].Rows.Select(r => r.AmountDisplay).ToArray());
    }

    [Fact]
    public async Task NothingIsSaidAboutAnEmptyReport_UntilItIsLoaded()
    {
        var vm = new GainByPayerViewModel(new FakeReportAgent());
        Assert.False(vm.IsEmpty);

        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task AFailureShowsAMessage_AndNoWrongFigures()
    {
        var agent = new FakeReportAgent { Spending = [DrainByPlaceViewModelTests.Eur()] };
        var vm    = new GainByPayerViewModel(agent);
        await vm.LoadAsync();

        agent.Fail = true;
        await vm.LoadAsync();

        Assert.Equal("Failed to load the report. Please try again.", vm.Error);
        Assert.Empty(vm.Currencies);
        Assert.False(vm.IsEmpty);
    }

    [Fact]
    public async Task AnAnswerThatArrivesLate_DoesNotReplaceTheNewerOne()
    {
        var agent  = new FakeReportAgent { Manual = true };
        var vm     = new GainByPayerViewModel(agent);
        var first  = vm.LoadAsync();
        var second = vm.LoadAsync();

        agent.Pending[1].SetResult(FakeReportAgent.Answer(DrainByPlaceViewModelTests.Chf()));
        await second;
        agent.Pending[0].SetResult(FakeReportAgent.Answer(DrainByPlaceViewModelTests.Eur()));
        await first;

        Assert.Equal(["CHF"], vm.Currencies.Select(c => c.CurrencyCode).ToArray());
    }
}
