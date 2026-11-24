using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.Search;

/// <summary>A date of the date filter, with an optional time of day (without one the date means the whole day).</summary>
public sealed record DateBound(DateTime Date, TimeOnly? Time);

/// <summary>The search box together with the filters of the transaction list; they combine (AND).</summary>
public sealed record TransactionFilter(
    SearchQuery Query,
    IReadOnlySet<TransactionType> Types,
    DateBound? From,
    DateBound? To)
{
    public static readonly TransactionFilter None =
        new(SearchQuery.Empty, new HashSet<TransactionType>(), null, null);

    public bool IsActive => !Query.IsEmpty || Types.Count > 0 || From is not null || To is not null;

    public bool Matches(Transaction transaction, TransactionSearchData data) =>
        (Types.Count == 0 || Types.Contains(transaction.Type))
        && InDateRange(transaction.TransactionDate.LocalDateTime)
        && TransactionSearch.Matches(data, Query);

    private bool InDateRange(DateTime local)
    {
        var (start, end) = Resolve(From, To);
        return (start is null || local >= start) && (end is null || local <= end);
    }

    /// <summary>
    /// The range the date fields stand for. With both fields set: from the start of "From" (00:00 or its time) to the end of
    /// "To" (the end of the day or of its minute). With one field set: that whole day, or exactly that minute when it has a time.
    /// </summary>
    public static (DateTime? Start, DateTime? End) Resolve(DateBound? from, DateBound? to)
    {
        var startBound = from ?? to;
        var endBound   = to ?? from;
        return (startBound is null ? null : StartOf(startBound), endBound is null ? null : EndOf(endBound));
    }

    private static DateTime StartOf(DateBound bound) =>
        bound.Date.Date + (bound.Time?.ToTimeSpan() ?? TimeSpan.Zero);

    private static DateTime EndOf(DateBound bound) =>
        bound.Time is { } time
            ? bound.Date.Date + time.ToTimeSpan() + TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(1)
            : bound.Date.Date + TimeSpan.FromDays(1) - TimeSpan.FromTicks(1);
}
