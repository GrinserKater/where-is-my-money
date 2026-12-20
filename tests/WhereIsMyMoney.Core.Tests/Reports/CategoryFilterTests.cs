using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The categories that a report counts (#87).</summary>
public class CategoryFilterTests
{
    private readonly Guid _a = Guid.CreateVersion7();
    private readonly Guid _b = Guid.CreateVersion7();

    [Fact]
    public void NothingChosen_IsEmpty_AndSoIsTheFilterThatHasNone()
    {
        Assert.True(CategoryFilter.None.IsEmpty);
        Assert.True(new CategoryFilter([], false).IsEmpty);
    }

    [Fact]
    public void ACategoryOrNoCategory_IsNotEmpty()
    {
        Assert.False(new CategoryFilter([_a], false).IsEmpty);
        Assert.False(new CategoryFilter([], true).IsEmpty);
    }

    [Fact]
    public void TwoFiltersAreEqual_WhenTheyChooseTheSameCategories_InAnyOrder()
    {
        Assert.Equal(new CategoryFilter([_a, _b], true), new CategoryFilter([_b, _a, _a], true));
        Assert.Equal(new CategoryFilter([_a, _b], true).GetHashCode(), new CategoryFilter([_b, _a], true).GetHashCode());
    }

    [Fact]
    public void TwoFiltersAreNotEqual_WhenTheCategoriesOrNoCategoryDiffer()
    {
        Assert.NotEqual(new CategoryFilter([_a], false), new CategoryFilter([_a, _b], false));
        Assert.NotEqual(new CategoryFilter([_a], false), new CategoryFilter([_b], false));
        Assert.NotEqual(new CategoryFilter([_a], false), new CategoryFilter([_a], true));
    }

    [Fact]
    public void TheReportFilterHasNoCategoriesChosen_Unless_ItIsGivenSome()
    {
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth).Categories.IsEmpty);
        Assert.True(ReportFilter.AllTime.Categories.IsEmpty);
        Assert.Equal(new CategoryFilter([_a], false), new ReportFilter(ReportPeriod.ThisMonth, new CategoryFilter([_a], false)).Categories);
    }
}
