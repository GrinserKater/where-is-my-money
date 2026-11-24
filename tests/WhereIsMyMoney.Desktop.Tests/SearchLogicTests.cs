using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.Search;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The search box: parsing, matching, the type and date filters, and the highlighting.</summary>
public class SearchLogicTests
{
    private static readonly Currency Eur = new() { Code = "EUR", Name = "Euro" };

    private static TransactionSearchData Data(string[]? texts = null, params decimal[] amounts) =>
        new(texts ?? [], amounts);

    private static Transaction Tx(TransactionType type = TransactionType.Expense, DateTime? local = null) => new()
    {
        Id = Guid.CreateVersion7(), AccountId = Guid.NewGuid(), Type = type, Amount = 10m, ConvertedAmount = 10m,
        Currency = Eur, AccountCurrencyCode = "EUR", ExchangeRate = 1m, IsDebit = true,
        TransactionDate = new DateTimeOffset(
            DateTime.SpecifyKind(local ?? new DateTime(2026, 11, 20, 10, 30, 0), DateTimeKind.Local)),
        CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
    };

    // ── Parsing ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ABlankSearch_HasNoTerms(string? text)
    {
        var query = SearchQuery.Parse(text);

        Assert.True(query.IsEmpty);
        Assert.Empty(query.HighlightWords);
    }

    [Fact]
    public void WordsAreSeparatedBySpaces_AndAnyWhitespace()
    {
        var query = SearchQuery.Parse("  coffee \t shop  ");

        Assert.Equal([new WordTerm("coffee"), new WordTerm("shop")], query.Terms);
    }

    [Theory]
    [InlineData("27", 27)]
    [InlineData("27.5", 27.5)]
    [InlineData("27,5", 27.5)]
    [InlineData("-27", 27)]
    [InlineData("+3.10", 3.10)]
    [InlineData("0,99", 0.99)]
    public void ANumber_IsAnAmountToo_WithADotOrACommaAndNoSign(string token, double value)
    {
        var term = Assert.IsType<NumberTerm>(Assert.Single(SearchQuery.Parse(token).Terms));

        Assert.Equal((decimal)value, term.Value);
        Assert.Equal(token, term.Text);
    }

    [Theory]
    [InlineData("10..50", 10, 50)]
    [InlineData("10.5..50,25", 10.5, 50.25)]
    [InlineData("50..10", 10, 50)]
    [InlineData("-10..-50", 10, 50)]
    public void ARange_HasInclusiveBounds_InAnyOrder(string token, double min, double max)
    {
        var term = Assert.IsType<RangeTerm>(Assert.Single(SearchQuery.Parse(token).Terms));

        Assert.Equal(((decimal)min, (decimal)max), (term.Min, term.Max));
    }

    [Theory]
    [InlineData("10..")]
    [InlineData("..50")]
    [InlineData("a..b")]
    [InlineData("1.2.3")]
    [InlineData("10...50")]
    [InlineData("20.11.2026")]
    public void AnythingElse_IsAWord(string token)
    {
        Assert.IsType<WordTerm>(Assert.Single(SearchQuery.Parse(token).Terms));
    }

    [Fact]
    public void TheHighlightWords_AreTheWordsAndTheNumbers_NotTheRanges()
    {
        var query = SearchQuery.Parse("coffee 27 10..50 COFFEE");

        Assert.Equal(["coffee", "27"], query.HighlightWords);
    }

    // ── Matching ────────────────────────────────────────────────────────────────

    [Fact]
    public void AWord_MatchesAnyTextAsACaseInsensitiveSubstring()
    {
        var data = Data(["Weekly Shopping", "Food › Groceries", "Corner shop"]);

        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("shopping")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("GROCER")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("corner")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("food")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("pharmacy")));
    }

    [Fact]
    public void SeveralWords_MustAllMatch_EachInAnyText()
    {
        var data = Data(["Weekly shopping", "Groceries", "Shop"]);

        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("weekly groceries")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("shop weekly")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("weekly pharmacy")));
    }

    [Fact]
    public void AnEmptySearch_MatchesEverything()
    {
        Assert.True(TransactionSearch.Matches(Data(), SearchQuery.Empty));
        Assert.True(TransactionSearch.Matches(Data(["x"], 5m), SearchQuery.Parse("  ")));
    }

    [Fact]
    public void ANumber_MatchesAnAmountExactly_NotAsAPrefix()
    {
        var data = Data(["lunch"], 27.00m);

        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("27")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("27.0")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("27,00")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("2")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("270")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("27.5")));
    }

    [Fact]
    public void ANumber_AlsoMatchesTheTexts()
    {
        var data = Data(["Room 42"], 10m);

        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("42")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("room 42")));
    }

    [Fact]
    public void ANumber_MatchesTheShownAndTheOriginalAmount_WithoutTheSign()
    {
        var data = Data([], 108m, 100m);

        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("100")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("-108")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("50")));
    }

    [Fact]
    public void ARange_IsInclusive_AndMatchesEitherAmount()
    {
        var data = Data([], 108m, 100m);

        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("100..108")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("0..100")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("108..200")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("101..107")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("200..300")));
    }

    [Fact]
    public void WordsAndAmounts_Combine()
    {
        var data = Data(["Coffee"], 4.50m);

        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("coffee 4,5")));
        Assert.True(TransactionSearch.Matches(data, SearchQuery.Parse("coffee 1..5")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("coffee 10..20")));
        Assert.False(TransactionSearch.Matches(data, SearchQuery.Parse("tea 4.5")));
    }

    [Fact]
    public void MatchesAmount_SaysWhetherANumberOrARangeHitTheAmount()
    {
        var data = Data(["Room 42"], 27m);

        Assert.True(TransactionSearch.MatchesAmount(data, SearchQuery.Parse("27")));
        Assert.True(TransactionSearch.MatchesAmount(data, SearchQuery.Parse("20..30")));
        Assert.False(TransactionSearch.MatchesAmount(data, SearchQuery.Parse("42")));       // only in the text
        Assert.False(TransactionSearch.MatchesAmount(data, SearchQuery.Parse("room")));
        Assert.False(TransactionSearch.MatchesAmount(data, SearchQuery.Empty));
    }

    // ── The type filter ─────────────────────────────────────────────────────────

    [Fact]
    public void NoTypesSelected_MeansEveryType()
    {
        var filter = TransactionFilter.None;

        foreach (var type in Enum.GetValues<TransactionType>())
            Assert.True(filter.Matches(Tx(type), Data()));
        Assert.False(filter.IsActive);
    }

    [Fact]
    public void SeveralTypes_CanBeSelected()
    {
        var filter = TransactionFilter.None with { Types = new HashSet<TransactionType> { TransactionType.Income, TransactionType.Transfer } };

        Assert.True(filter.Matches(Tx(TransactionType.Income), Data()));
        Assert.True(filter.Matches(Tx(TransactionType.Transfer), Data()));
        Assert.False(filter.Matches(Tx(TransactionType.Expense), Data()));
        Assert.False(filter.Matches(Tx(TransactionType.BalanceAdjustment), Data()));
        Assert.True(filter.IsActive);
    }

    // ── The date filter ─────────────────────────────────────────────────────────

    private static DateBound Bound(int day, int? hour = null, int? minute = null, int month = 11) =>
        new(new DateTime(2026, month, day), hour is null ? null : new TimeOnly(hour.Value, minute ?? 0));

    private static bool InRange(DateBound? from, DateBound? to, DateTime local) =>
        (TransactionFilter.None with { From = from, To = to }).Matches(Tx(local: local), Data());

    [Fact]
    public void ADateWithoutATime_MeansTheWholeDay()
    {
        var from = Bound(20);

        Assert.True(InRange(from, null, new DateTime(2026, 11, 20, 0, 0, 0)));
        Assert.True(InRange(from, null, new DateTime(2026, 11, 20, 13, 20, 0)));
        Assert.True(InRange(from, null, new DateTime(2026, 11, 20, 23, 59, 59)));
        Assert.False(InRange(from, null, new DateTime(2026, 11, 19, 23, 59, 0)));
        Assert.False(InRange(from, null, new DateTime(2026, 11, 21, 0, 0, 0)));
    }

    [Fact]
    public void OnlyTheToDate_AlsoMeansThatWholeDay()
    {
        var to = Bound(20);

        Assert.True(InRange(null, to, new DateTime(2026, 11, 20, 8, 0, 0)));
        Assert.False(InRange(null, to, new DateTime(2026, 11, 19, 8, 0, 0)));
        Assert.False(InRange(null, to, new DateTime(2026, 11, 21, 8, 0, 0)));
    }

    [Fact]
    public void AnExactDateAndTime_MeansThatMinute()
    {
        var from = Bound(20, 13, 20);

        Assert.True(InRange(from, null, new DateTime(2026, 11, 20, 13, 20, 0)));
        Assert.True(InRange(from, null, new DateTime(2026, 11, 20, 13, 20, 59)));
        Assert.False(InRange(from, null, new DateTime(2026, 11, 20, 13, 19, 59)));
        Assert.False(InRange(from, null, new DateTime(2026, 11, 20, 13, 21, 0)));
        Assert.True(InRange(null, from, new DateTime(2026, 11, 20, 13, 20, 30)));
    }

    [Fact]
    public void ARange_RunsFromTheStartOfFromToTheEndOfTo_Inclusively()
    {
        var from = Bound(10);          // from 00:00
        var to   = Bound(20);          // until 23:59

        Assert.True(InRange(from, to, new DateTime(2026, 11, 10, 0, 0, 0)));
        Assert.True(InRange(from, to, new DateTime(2026, 11, 15, 12, 0, 0)));
        Assert.True(InRange(from, to, new DateTime(2026, 11, 20, 23, 59, 0)));
        Assert.False(InRange(from, to, new DateTime(2026, 11, 9, 23, 59, 0)));
        Assert.False(InRange(from, to, new DateTime(2026, 11, 21, 0, 0, 0)));
    }

    [Fact]
    public void ARange_UsesTheTimesOfBothEnds_WhenGiven()
    {
        var from = Bound(10, 13, 20);
        var to   = Bound(20, 2, 10);

        Assert.False(InRange(from, to, new DateTime(2026, 11, 10, 13, 19, 0)));
        Assert.True(InRange(from, to, new DateTime(2026, 11, 10, 13, 20, 0)));
        Assert.True(InRange(from, to, new DateTime(2026, 11, 20, 2, 10, 45)));
        Assert.False(InRange(from, to, new DateTime(2026, 11, 20, 2, 11, 0)));
    }

    [Fact]
    public void ARange_CanMixADateWithATimeAndADateWithout()
    {
        Assert.True(InRange(Bound(10), Bound(20, 8, 0), new DateTime(2026, 11, 20, 8, 0, 30)));
        Assert.False(InRange(Bound(10), Bound(20, 8, 0), new DateTime(2026, 11, 20, 8, 1, 0)));
        Assert.False(InRange(Bound(10, 12, 0), Bound(20), new DateTime(2026, 11, 10, 11, 59, 0)));
        Assert.True(InRange(Bound(10, 12, 0), Bound(20), new DateTime(2026, 11, 20, 23, 59, 0)));
    }

    [Fact]
    public void AReversedRange_MatchesNothing()
    {
        Assert.False(InRange(Bound(20), Bound(10), new DateTime(2026, 11, 15, 12, 0, 0)));
    }

    [Fact]
    public void Resolve_GivesTheRangeOfTheFields()
    {
        var (start, end) = TransactionFilter.Resolve(Bound(10), Bound(20, 2, 10));

        Assert.Equal(new DateTime(2026, 11, 10, 0, 0, 0), start);
        Assert.Equal(new DateTime(2026, 11, 20, 2, 11, 0) - TimeSpan.FromTicks(1), end);
        Assert.Equal((null, null), TransactionFilter.Resolve(null, null));
    }

    [Fact]
    public void TheDatesAreComparedInLocalTime_AsTheyAreShownInTheList()
    {
        var utc = new DateTimeOffset(2026, 11, 20, 23, 30, 0, TimeSpan.Zero);
        var tx  = Tx() with { TransactionDate = utc };
        var localDay = utc.LocalDateTime.Date;
        var filter = TransactionFilter.None with { From = new DateBound(localDay, null) };

        Assert.True(filter.Matches(tx, Data()));
        Assert.False((TransactionFilter.None with { From = new DateBound(localDay.AddDays(1), null) }).Matches(tx, Data()));
    }

    // ── Everything combined ─────────────────────────────────────────────────────

    [Fact]
    public void TheSearchTheTypesAndTheDates_Combine()
    {
        var filter = new TransactionFilter(
            SearchQuery.Parse("coffee"), new HashSet<TransactionType> { TransactionType.Expense }, Bound(20), null);
        var tx = Tx(TransactionType.Expense, new DateTime(2026, 11, 20, 9, 0, 0));

        Assert.True(filter.Matches(tx, Data(["Coffee"])));
        Assert.False(filter.Matches(tx, Data(["Tea"])));
        Assert.False(filter.Matches(Tx(TransactionType.Income, new DateTime(2026, 11, 20, 9, 0, 0)), Data(["Coffee"])));
        Assert.False(filter.Matches(Tx(TransactionType.Expense, new DateTime(2026, 11, 21, 9, 0, 0)), Data(["Coffee"])));
        Assert.True(filter.IsActive);
    }

    // ── The highlighting ────────────────────────────────────────────────────────

    [Fact]
    public void Split_WithoutWords_GivesTheTextAsOnePiece()
    {
        Assert.Equal([new TextPart("Groceries")], TextHighlighter.Split("Groceries", []));
        Assert.Empty(TextHighlighter.Split("", ["x"]));
    }

    [Fact]
    public void Split_MarksEveryOccurrence_CaseInsensitively_KeepingTheOriginalCase()
    {
        var parts = TextHighlighter.Split("Shop at the SHOP, shop!", ["shop"]);

        Assert.Equal(
            [new TextPart("Shop", false, true), new TextPart(" at the "), new TextPart("SHOP", false, true),
             new TextPart(", "), new TextPart("shop", false, true), new TextPart("!")],
            parts);
    }

    [Fact]
    public void Split_MergesOverlappingAndTouchingMatches()
    {
        Assert.Equal(
            [new TextPart("xx"), new TextPart("abcd", false, true), new TextPart("yy")],
            TextHighlighter.Split("xxabcdyy", ["abc", "bcd"]));
        Assert.Equal(
            [new TextPart("abcd", false, true)],
            TextHighlighter.Split("abcd", ["ab", "cd"]));
    }

    [Fact]
    public void Split_KeepsTheDimmedFlagOnEveryPiece()
    {
        var parts = TextHighlighter.Split(", Shop", ["shop"], dimmed: true);

        Assert.All(parts, p => Assert.True(p.IsDimmed));
        Assert.Equal([new TextPart(", ", true), new TextPart("Shop", true, true)], parts);
    }

    [Fact]
    public void Split_IgnoresEmptyWords_AndTextWithoutMatches()
    {
        Assert.Equal([new TextPart("Shop")], TextHighlighter.Split("Shop", ["", "zzz"]));
    }
}
