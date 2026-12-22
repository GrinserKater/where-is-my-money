namespace WhereIsMyMoney.Core.Reports;

/// <summary>What a report counts: the period, the categories, the accounts and the tags.</summary>
public sealed record ReportFilter(ReportPeriod Period, CategoryFilter Categories, AccountFilter Accounts, TagFilter Tags)
{
    public ReportFilter(ReportPeriod period, CategoryFilter categories, AccountFilter accounts) : this(period, categories, accounts, TagFilter.None)
    {
    }

    public ReportFilter(ReportPeriod period, CategoryFilter categories) : this(period, categories, AccountFilter.None, TagFilter.None)
    {
    }

    public ReportFilter(ReportPeriod period) : this(period, CategoryFilter.None, AccountFilter.None, TagFilter.None)
    {
    }

    /// <summary>No limit: every transaction counts.</summary>
    public static ReportFilter AllTime { get; } = new(ReportPeriod.AllTime);
}
