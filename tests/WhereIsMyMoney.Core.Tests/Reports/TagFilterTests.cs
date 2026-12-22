using WhereIsMyMoney.Core.Reports;

namespace WhereIsMyMoney.Core.Tests.Reports;

/// <summary>The tags that a report counts (#89): which ones, and whether a transaction needs all of them or any.</summary>
public class TagFilterTests
{
    private readonly Guid _a = Guid.CreateVersion7();
    private readonly Guid _b = Guid.CreateVersion7();

    [Fact]
    public void NothingChosen_IsEmpty_AndSoIsTheFilterThatHasNone()
    {
        Assert.True(TagFilter.None.IsEmpty);
        Assert.True(new TagFilter([]).IsEmpty);
        Assert.True(new TagFilter([], TagMatch.All).IsEmpty);
    }

    [Fact]
    public void ATag_IsNotEmpty()
    {
        Assert.False(new TagFilter([_a]).IsEmpty);
        Assert.False(new TagFilter([_a], TagMatch.All).IsEmpty);
    }

    [Fact]
    public void TheDefaultMatch_IsAny()
    {
        Assert.Equal(TagMatch.Any, new TagFilter([_a, _b]).Match);
        Assert.Equal(TagMatch.Any, TagFilter.None.Match);
    }

    [Fact]
    public void TheMatchIsKept_WhenTagsAreChosen()
    {
        Assert.Equal(TagMatch.All, new TagFilter([_a, _b], TagMatch.All).Match);
        Assert.Equal(TagMatch.Any, new TagFilter([_a, _b], TagMatch.Any).Match);
    }

    [Fact]
    public void WithoutTags_TheMatchIsAny_WhateverItIsGiven()
    {
        Assert.Equal(TagMatch.Any, new TagFilter([], TagMatch.All).Match);
    }

    [Fact]
    public void TheFilterKeepsTheTagsOnce()
    {
        var filter = new TagFilter([_a, _b, _a]);

        Assert.Equal(2, filter.Ids.Count);
        Assert.Contains(_a, filter.Ids);
        Assert.Contains(_b, filter.Ids);
    }

    [Fact]
    public void TwoFiltersAreEqual_WhenTheyChooseTheSameTagsTheSameWay_InAnyOrder()
    {
        Assert.Equal(new TagFilter([_a, _b]), new TagFilter([_b, _a, _a]));
        Assert.Equal(new TagFilter([_a, _b], TagMatch.All), new TagFilter([_b, _a], TagMatch.All));
        Assert.Equal(new TagFilter([_a, _b]).GetHashCode(), new TagFilter([_b, _a]).GetHashCode());
        Assert.Equal(new TagFilter([_a, _b], TagMatch.All).GetHashCode(), new TagFilter([_b, _a], TagMatch.All).GetHashCode());
        Assert.Equal(TagFilter.None, new TagFilter([]));
    }

    [Fact]
    public void TwoFiltersAreNotEqual_WhenTheTagsOrTheMatchDiffer()
    {
        Assert.NotEqual(new TagFilter([_a]), new TagFilter([_a, _b]));
        Assert.NotEqual(new TagFilter([_a]), new TagFilter([_b]));
        Assert.NotEqual(new TagFilter([_a]), TagFilter.None);
        Assert.NotEqual(new TagFilter([_a, _b], TagMatch.Any), new TagFilter([_a, _b], TagMatch.All));
    }

    [Fact]
    public void WithoutTags_TheMatchMakesNoDifference()
    {
        Assert.Equal(new TagFilter([], TagMatch.All), TagFilter.None);
        Assert.Equal(new TagFilter([], TagMatch.All).GetHashCode(), TagFilter.None.GetHashCode());
    }

    [Fact]
    public void TheReportFilterHasNoTagsChosen_Unless_ItIsGivenSome()
    {
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth).Tags.IsEmpty);
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None).Tags.IsEmpty);
        Assert.True(new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None, AccountFilter.None).Tags.IsEmpty);
        Assert.True(ReportFilter.AllTime.Tags.IsEmpty);
        Assert.Equal(new TagFilter([_a], TagMatch.All),
            new ReportFilter(ReportPeriod.ThisMonth, CategoryFilter.None, AccountFilter.None, new TagFilter([_a], TagMatch.All)).Tags);
    }

    [Fact]
    public void TwoReportFiltersAreEqual_OnlyWhenTheTagsAre()
    {
        ReportFilter With(TagFilter tags) => new(ReportPeriod.ThisMonth, CategoryFilter.None, AccountFilter.None, tags);

        Assert.Equal(With(new TagFilter([_a, _b])), With(new TagFilter([_b, _a])));
        Assert.NotEqual(With(new TagFilter([_a])), With(new TagFilter([_b])));
        Assert.NotEqual(With(new TagFilter([_a, _b])), With(new TagFilter([_a, _b], TagMatch.All)));
        Assert.NotEqual(With(new TagFilter([_a])), With(TagFilter.None));
    }
}
