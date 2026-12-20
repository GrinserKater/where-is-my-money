namespace WhereIsMyMoney.Persistence.Repositories;

/// <summary>
/// The categories that the sums of the reports count: the transactions whose own category is one of <paramref name="Ids"/> (a category does not
/// bring in its subcategories), and with <paramref name="IncludeNone"/> the transactions without a category. Nothing chosen is no filter.
/// </summary>
public sealed record TransactionCategoryFilter(IReadOnlyCollection<Guid> Ids, bool IncludeNone)
{
    public bool IsEmpty => Ids.Count == 0 && !IncludeNone;
}
