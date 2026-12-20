using System.Globalization;
using WhereIsMyMoney.Core.Reports;
using WhereIsMyMoney.Desktop.ViewModels.Reports;

namespace WhereIsMyMoney.Desktop.Tests.Reports;

/// <summary>The report "Drain · By place" (#85): the spending at each counterparty, a card per currency.</summary>
public class DrainByPlaceViewModelTests
{
    internal static CurrencyFacet Eur() => new()
    {
        CurrencyCode = "EUR",
        Total        = 1500m,
        Rows         =
        [
            new FacetRow { Id = Guid.CreateVersion7(), Name = "Lidl", Amount = 1000m, Share = 2m / 3m },
            new FacetRow { Id = null, Name = FacetRow.NoPayeeName, Amount = 500m, Share = 1m / 3m },
        ],
    };

    internal static CurrencyFacet Chf() => new()
    {
        CurrencyCode = "CHF",
        Total        = 40m,
        Rows         = [new FacetRow { Id = Guid.CreateVersion7(), Name = "Migros", Amount = 40m, Share = 1m }],
    };

    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.CurrentCulture);

    [Fact]
    public void TheReportIsCalledDrainByPlace() =>
        Assert.Equal("Drain · By place", new DrainByPlaceViewModel(new FakeReportAgent()).Title);

    [Fact]
    public void AnEmptyReportOfSpending_SaysThereAreNoExpensesYet() =>
        Assert.Equal("No expenses in this period.", new DrainByPlaceViewModel(new FakeReportAgent()).EmptyText);

    [Fact]
    public async Task LoadingAsksForTheSpendingByCounterparty_NotByCategory()
    {
        var agent = new FakeReportAgent();
        var vm    = new DrainByPlaceViewModel(agent);

        await vm.LoadAsync();

        Assert.Equal(1, agent.CounterpartyCalls);
        Assert.Empty(agent.Calls);
    }

    [Fact]
    public async Task EachCurrencyHasACardWithTheCounterpartiesAndTheirFigures()
    {
        var vm = new DrainByPlaceViewModel(new FakeReportAgent { Spending = [Eur(), Chf()] });

        await vm.LoadAsync();

        Assert.Equal(["EUR", "CHF"], vm.Currencies.Select(c => c.CurrencyCode).ToArray());
        Assert.Equal([Money(1500m), Money(40m)], vm.Currencies.Select(c => c.TotalDisplay).ToArray());
        Assert.Equal(["Lidl", "No payee"], vm.Currencies[0].Rows.Select(r => r.Name).ToArray());
        Assert.Equal([Money(1000m), Money(500m)], vm.Currencies[0].Rows.Select(r => r.AmountDisplay).ToArray());
    }

    [Fact]
    public async Task NothingIsSaidAboutAnEmptyReport_UntilItIsLoaded()
    {
        var vm = new DrainByPlaceViewModel(new FakeReportAgent());
        Assert.False(vm.IsEmpty);

        await vm.LoadAsync();

        Assert.True(vm.IsEmpty);
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task AFailureShowsAMessage_AndNoWrongFigures()
    {
        var agent = new FakeReportAgent { Spending = [Eur()] };
        var vm    = new DrainByPlaceViewModel(agent);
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
        var agent = new FakeReportAgent { Manual = true };
        var vm    = new DrainByPlaceViewModel(agent);
        var first  = vm.LoadAsync();
        var second = vm.LoadAsync();

        agent.Pending[1].SetResult(FakeReportAgent.Answer(Chf()));
        await second;
        agent.Pending[0].SetResult(FakeReportAgent.Answer(Eur()));
        await first;

        Assert.Equal(["CHF"], vm.Currencies.Select(c => c.CurrencyCode).ToArray());
    }
}
