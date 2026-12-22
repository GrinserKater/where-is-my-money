namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>
/// The tags that the sums of the reports count: with <paramref name="MatchAll"/> false the transactions that have at least one of the tags
/// <paramref name="Ids"/>, with it true the transactions that have every one of them. A transaction counts once, however many of the tags it
/// has. Nothing chosen is no filter.
/// </summary>
public sealed record TransactionTagFilter(IReadOnlyCollection<Guid> Ids, bool MatchAll)
{
    public bool IsEmpty => Ids.Count == 0;
}
