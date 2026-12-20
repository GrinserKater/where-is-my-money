namespace WhereIsMyMoney.Core.Reports;

/// <summary>The kinds of the period of a report: the presets that are worked out from today, and the range that the user chooses.</summary>
public enum ReportPeriodKind
{
    ThisMonth,
    LastMonth,
    Last3Months,
    ThisYear,
    AllTime,
    Custom,
}

/// <summary>Whole days, both ends included; an end that is null is no limit.</summary>
public readonly record struct DateRange(DateOnly? From, DateOnly? To);

/// <summary>The period that a report counts: a preset or a range of days of the user's choice.</summary>
public sealed record ReportPeriod
{
    private ReportPeriod(ReportPeriodKind kind, DateOnly? from = null, DateOnly? to = null)
    {
        Kind = kind;
        From = from;
        To   = to;
    }

    public ReportPeriodKind Kind { get; }

    /// <summary>The first day of a custom range; null is no limit. The presets have none: they are worked out from today.</summary>
    public DateOnly? From { get; }

    /// <summary>The last day of a custom range; null is no limit. The presets have none: they are worked out from today.</summary>
    public DateOnly? To { get; }

    /// <summary>The whole current month.</summary>
    public static ReportPeriod ThisMonth { get; } = new(ReportPeriodKind.ThisMonth);

    /// <summary>The whole previous month.</summary>
    public static ReportPeriod LastMonth { get; } = new(ReportPeriodKind.LastMonth);

    /// <summary>The current month and the two months before it, all of them whole.</summary>
    public static ReportPeriod Last3Months { get; } = new(ReportPeriodKind.Last3Months);

    /// <summary>The whole current year.</summary>
    public static ReportPeriod ThisYear { get; } = new(ReportPeriodKind.ThisYear);

    /// <summary>No limit: everything, the future too.</summary>
    public static ReportPeriod AllTime { get; } = new(ReportPeriodKind.AllTime);

    /// <summary>The days from <paramref name="from"/> to <paramref name="to"/>, both included; an end that is null is no limit.</summary>
    public static ReportPeriod Custom(DateOnly? from, DateOnly? to) => new(ReportPeriodKind.Custom, from, to);

    /// <summary>Whether the period can be counted: only a custom range that starts after it ends cannot.</summary>
    public bool IsValid => From is not { } from || To is not { } to || from <= to;

    /// <summary>The days of the period, when today is <paramref name="today"/>.</summary>
    public DateRange Resolve(DateOnly today)
    {
        var firstOfMonth = new DateOnly(today.Year, today.Month, 1);
        var lastOfMonth  = firstOfMonth.AddMonths(1).AddDays(-1);
        return Kind switch
        {
            ReportPeriodKind.ThisMonth   => new DateRange(firstOfMonth, lastOfMonth),
            ReportPeriodKind.LastMonth   => new DateRange(firstOfMonth.AddMonths(-1), firstOfMonth.AddDays(-1)),
            ReportPeriodKind.Last3Months => new DateRange(firstOfMonth.AddMonths(-2), lastOfMonth),
            ReportPeriodKind.ThisYear    => new DateRange(new DateOnly(today.Year, 1, 1), new DateOnly(today.Year, 12, 31)),
            ReportPeriodKind.AllTime     => new DateRange(null, null),
            _                            => new DateRange(From, To),
        };
    }
}
