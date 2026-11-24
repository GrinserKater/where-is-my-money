namespace WhereIsMyMoney.Desktop.Search;

/// <summary>The rules of the search box: every term must match (AND), each against any text or amount of the transaction.</summary>
public static class TransactionSearch
{
    public static bool Matches(TransactionSearchData data, SearchQuery query) =>
        query.Terms.All(term => Matches(data, term));

    private static bool Matches(TransactionSearchData data, SearchTerm term) => term switch
    {
        WordTerm word     => ContainsText(data, word.Text),
        NumberTerm number => ContainsText(data, number.Text) || data.Amounts.Any(a => a == number.Value),
        RangeTerm range   => data.Amounts.Any(a => a >= range.Min && a <= range.Max),
        _                 => false,
    };

    /// <summary>Whether the amount of the transaction is what a number or a range of the query matched.</summary>
    public static bool MatchesAmount(TransactionSearchData data, SearchQuery query) =>
        query.Terms.Any(term => term switch
        {
            NumberTerm number => data.Amounts.Any(a => a == number.Value),
            RangeTerm range   => data.Amounts.Any(a => a >= range.Min && a <= range.Max),
            _                 => false,
        });

    private static bool ContainsText(TransactionSearchData data, string text) =>
        data.Texts.Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase));
}
