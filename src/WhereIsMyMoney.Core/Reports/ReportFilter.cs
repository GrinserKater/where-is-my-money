namespace WhereIsMyMoney.Core.Reports;

/// <summary>What a report counts: the period, the categories and the accounts (the filter by tag will join them).</summary>
public sealed record ReportFilter(ReportPeriod Period, CategoryFilter Categories, AccountFilter Accounts)
{
    public ReportFilter(ReportPeriod period, CategoryFilter categories) : this(period, categories, AccountFilter.None)
    {
    }

    public ReportFilter(ReportPeriod period) : this(period, CategoryFilter.None, AccountFilter.None)
    {
    }

    /// <summary>No limit: every transaction counts.</summary>
    public static ReportFilter AllTime { get; } = new(ReportPeriod.AllTime);
}
