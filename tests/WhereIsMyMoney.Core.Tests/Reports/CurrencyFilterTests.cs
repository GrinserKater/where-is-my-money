using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The currencies that a report counts (#111).</summary>
public class CurrencyFilterTests
{
    [Fact]
    public void NothingChosen_IsEmpty_AndSoIsTheFilterThatHasNone()
    {
        Assert.True(CurrencyFilter.None.IsEmpty);
        Assert.True(new CurrencyFilter([]).IsEmpty);
    }

    [Fact]
    public void ACurrency_IsNotEmpty()
    {
        Assert.False(new CurrencyFilter(["EUR"]).IsEmpty);
    }

    [Fact]
    public void TheFilterKeepsTheCodesOnce()
    {
        var filter = new CurrencyFilter(["EUR", "CHF", "EUR"]);

        Assert.Equal(2, filter.Codes.Count);
        Assert.Contains("EUR", filter.Codes);
        Assert.Contains("CHF", filter.Codes);
    }

    [Fact]
    public void TheCodesAreComparedAsTheyAre_UpperAndLowerCaseDiffer()
    {
        Assert.NotEqual(new CurrencyFilter(["EUR"]), new CurrencyFilter(["eur"]));
    }

    [Fact]
    public void TwoFiltersAreEqual_WhenTheyChooseTheSameCurrencies_InAnyOrder()
    {
        Assert.Equal(new CurrencyFilter(["EUR", "CHF"]), new CurrencyFilter(["CHF", "EUR", "EUR"]));
        Assert.Equal(new CurrencyFilter(["EUR", "CHF"]).GetHashCode(), new CurrencyFilter(["CHF", "EUR"]).GetHashCode());
        Assert.Equal(CurrencyFilter.None, new CurrencyFilter([]));
    }

    [Fact]
    public void TwoFiltersAreNotEqual_WhenTheCurrenciesDiffer()
    {
        Assert.NotEqual(new CurrencyFilter(["EUR"]), new CurrencyFilter(["EUR", "CHF"]));
        Assert.NotEqual(new CurrencyFilter(["EUR"]), new CurrencyFilter(["CHF"]));
        Assert.NotEqual(new CurrencyFilter(["EUR"]), CurrencyFilter.None);
    }

    [Fact]
    public void TheReportFilterHasNoCurrenciesChosen_Unless_ItIsGivenSome()
    {
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth).Currencies.IsEmpty);
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None).Currencies.IsEmpty);
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None, AccountFilter.None).Currencies.IsEmpty);
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None, AccountFilter.None, TagFilter.None).Currencies.IsEmpty);
        Assert.True(ReportFilter.AllTime.Currencies.IsEmpty);
        Assert.Equal(new CurrencyFilter(["CHF"]),
            new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None, AccountFilter.None, TagFilter.None, new CurrencyFilter(["CHF"])).Currencies);
    }

    [Fact]
    public void TwoReportFiltersAreEqual_OnlyWhenTheCurrenciesAre()
    {
        ReportFilter With(CurrencyFilter currencies) => new(ReportPeriod.ThisMonth, CategoryFilter.None, AccountFilter.None, TagFilter.None, currencies);

        Assert.Equal(With(new CurrencyFilter(["EUR", "CHF"])), With(new CurrencyFilter(["CHF", "EUR"])));
        Assert.NotEqual(With(new CurrencyFilter(["EUR"])), With(new CurrencyFilter(["CHF"])));
        Assert.NotEqual(With(new CurrencyFilter(["EUR"])), With(CurrencyFilter.None));
    }
}
