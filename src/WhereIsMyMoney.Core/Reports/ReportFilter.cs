namespace WhereIsMyMoney.Core.Reports;

/// <summary>What a report counts: for now the period (the filters by category, account and tag will join it).</summary>
public sealed record ReportFilter(ReportPeriod Period)
{
    /// <summary>No limit: every transaction counts.</summary>
    public static ReportFilter AllTime { get; } = new(ReportPeriod.AllTime);
}
