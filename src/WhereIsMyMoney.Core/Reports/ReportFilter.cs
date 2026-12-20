namespace WhereIsMyMoney.Core.Reports;

/// <summary>What a report counts: the period and the categories (the filters by account and tag will join them).</summary>
public sealed record ReportFilter(ReportPeriod Period, CategoryFilter Categories)
{
    public ReportFilter(ReportPeriod period) : this(period, CategoryFilter.None)
    {
    }

    /// <summary>No limit: every transaction counts.</summary>
    public static ReportFilter AllTime { get; } = new(ReportPeriod.AllTime);
}
