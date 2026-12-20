namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>The moments of the first and the last transaction of one type, in UTC ticks.</summary>
public sealed record TransactionDateRange(long FirstTicks, long LastTicks);
