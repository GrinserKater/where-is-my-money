namespace WhereIsMyMoney.Core.Reports;

/// <summary>The accounts that a report counts; no account chosen means all of them. The accounts are the same whatever their order.</summary>
public sealed record AccountFilter
{
    public AccountFilter(IEnumerable<Guid> ids)
    {
        Ids = ids.ToHashSet();
    }

    /// <summary>No account is chosen: every account counts.</summary>
    public static AccountFilter None { get; } = new([]);

    /// <summary>The chosen accounts.</summary>
    public IReadOnlySet<Guid> Ids { get; }

    public bool IsEmpty => Ids.Count == 0;

    public bool Equals(AccountFilter? other) => other is not null && Ids.SetEquals(other.Ids);

    public override int GetHashCode() => Ids.Aggregate(0, (hash, id) => hash ^ id.GetHashCode());
}
