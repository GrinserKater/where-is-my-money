using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The accounts that a report counts (#88).</summary>
public class AccountFilterTests
{
    private readonly Guid _a = Guid.CreateVersion7();
    private readonly Guid _b = Guid.CreateVersion7();

    [Fact]
    public void NothingChosen_IsEmpty_AndSoIsTheFilterThatHasNone()
    {
        Assert.True(AccountFilter.None.IsEmpty);
        Assert.True(new AccountFilter([]).IsEmpty);
    }

    [Fact]
    public void AnAccount_IsNotEmpty()
    {
        Assert.False(new AccountFilter([_a]).IsEmpty);
    }

    [Fact]
    public void TheFilterKeepsTheAccountsOnce()
    {
        var filter = new AccountFilter([_a, _b, _a]);

        Assert.Equal(2, filter.Ids.Count);
        Assert.Contains(_a, filter.Ids);
        Assert.Contains(_b, filter.Ids);
    }

    [Fact]
    public void TwoFiltersAreEqual_WhenTheyChooseTheSameAccounts_InAnyOrder()
    {
        Assert.Equal(new AccountFilter([_a, _b]), new AccountFilter([_b, _a, _a]));
        Assert.Equal(new AccountFilter([_a, _b]).GetHashCode(), new AccountFilter([_b, _a]).GetHashCode());
        Assert.Equal(AccountFilter.None, new AccountFilter([]));
    }

    [Fact]
    public void TwoFiltersAreNotEqual_WhenTheAccountsDiffer()
    {
        Assert.NotEqual(new AccountFilter([_a]), new AccountFilter([_a, _b]));
        Assert.NotEqual(new AccountFilter([_a]), new AccountFilter([_b]));
        Assert.NotEqual(new AccountFilter([_a]), AccountFilter.None);
    }

    [Fact]
    public void TheReportFilterHasNoAccountsChosen_Unless_ItIsGivenSome()
    {
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth).Accounts.IsEmpty);
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None).Accounts.IsEmpty);
        Assert.True(ReportFilter.AllTime.Accounts.IsEmpty);
        Assert.Equal(new AccountFilter([_a]), new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None, new AccountFilter([_a])).Accounts);
    }

    [Fact]
    public void TwoReportFiltersAreEqual_WhenThePeriodTheCategoriesAndTheAccountsAre()
    {
        var one = new ReportFilter(ReportPeriod.ThisMonth, new CategoryFilter([_a], false), new AccountFilter([_a, _b]));
        var two = new ReportFilter(ReportPeriod.ThisMonth, new CategoryFilter([_a], false), new AccountFilter([_b, _a]));

        Assert.Equal(one, two);
        Assert.NotEqual(one, one with { Accounts = new AccountFilter([_a]) });
    }
}
