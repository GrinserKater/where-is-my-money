namespace WhereIsMyMoney.Core.Reports;

/// <summary>The days of the first and the last transaction of a type, in the local time zone.</summary>
public sealed record DaySpan(DateOnly First, DateOnly Last);
