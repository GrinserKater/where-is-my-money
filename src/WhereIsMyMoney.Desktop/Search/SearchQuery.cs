using System.Globalization;
using System.Text.RegularExpressions;

namespace WhereIsMyMoney.Desktop.Search;

/// <summary>A word of the search box.</summary>
public abstract record SearchTerm(string Text);

/// <summary>A word that must appear in one of the texts of a transaction.</summary>
public sealed record WordTerm(string Text) : SearchTerm(Text);

/// <summary>A number: it must appear in one of the texts, or equal an amount of the transaction.</summary>
public sealed record NumberTerm(string Text, decimal Value) : SearchTerm(Text);

/// <summary>An amount range "10..50" (inclusive): an amount of the transaction must be within it.</summary>
public sealed record RangeTerm(string Text, decimal Min, decimal Max) : SearchTerm(Text);

/// <summary>
/// What the user typed in the search box: words separated by spaces, numbers and amount ranges written "10..50".
/// A number may use "." or "," as the decimal separator; its sign is ignored.
/// </summary>
public sealed class SearchQuery
{
    private const string Number = @"[+-]?(\d+(?:[.,]\d+)?)";
    private static readonly Regex NumberPattern = new($"^{Number}$", RegexOptions.Compiled);
    private static readonly Regex RangePattern  = new($@"^{Number}\.\.{Number}$", RegexOptions.Compiled);

    public static readonly SearchQuery Empty = new([]);

    public IReadOnlyList<SearchTerm> Terms { get; }

    public bool IsEmpty => Terms.Count == 0;

    private SearchQuery(IReadOnlyList<SearchTerm> terms) => Terms = terms;

    /// <summary>The words and numbers to highlight where they appear in a text (ranges are not text).</summary>
    public IReadOnlyList<string> HighlightWords =>
        Terms.Where(t => t is not RangeTerm).Select(t => t.Text).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public static SearchQuery Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Empty;

        var terms = new List<SearchTerm>();
        foreach (var token in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (RangePattern.Match(token) is { Success: true } range)
            {
                var a = ToDecimal(range.Groups[1].Value);
                var b = ToDecimal(range.Groups[2].Value);
                terms.Add(new RangeTerm(token, Math.Min(a, b), Math.Max(a, b)));
            }
            else if (NumberPattern.Match(token) is { Success: true } number)
                terms.Add(new NumberTerm(token, ToDecimal(number.Groups[1].Value)));
            else
                terms.Add(new WordTerm(token));
        }
        return terms.Count == 0 ? Empty : new SearchQuery(terms);
    }

    private static decimal ToDecimal(string text) =>
        decimal.Parse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture);
}
