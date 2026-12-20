namespace WhereIsMyMoney.Core.Reports;

/// <summary>
/// The categories that a report counts: the transactions whose own category is among <see cref="Ids"/> (a category chosen alone does not bring in
/// its subcategories), and with <see cref="IncludeNone"/> the transactions without a category. Nothing chosen counts every category.
/// </summary>
public sealed record CategoryFilter
{
    public CategoryFilter(IEnumerable<Guid> ids, bool includeNone)
    {
        Ids         = ids.ToHashSet();
        IncludeNone = includeNone;
    }

    /// <summary>Nothing chosen: every category counts.</summary>
    public static CategoryFilter None { get; } = new([], false);

    public IReadOnlySet<Guid> Ids { get; }

    public bool IncludeNone { get; }

    /// <summary>Nothing is chosen, so the filter lets everything through.</summary>
    public bool IsEmpty => Ids.Count == 0 && !IncludeNone;

    public bool Equals(CategoryFilter? other) => other is not null && IncludeNone == other.IncludeNone && Ids.SetEquals(other.Ids);

    public override int GetHashCode() => Ids.Aggregate(IncludeNone ? 1 : 0, (hash, id) => hash ^ id.GetHashCode());
}
