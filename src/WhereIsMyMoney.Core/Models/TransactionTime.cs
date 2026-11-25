namespace WhereIsMyMoney.Core.Models;

public static class TransactionTime
{
    /// <summary>
    /// The moment of a transaction typed as a date and a time of day: the wall-clock value is kept as written and gets
    /// the offset that <paramref name="zone"/> has on that date. Shared by the transaction dialog and the import.
    /// </summary>
    public static DateTimeOffset Compose(DateTime date, int hour, int minute, TimeZoneInfo zone)
    {
        var local = new DateTime(date.Year, date.Month, date.Day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
