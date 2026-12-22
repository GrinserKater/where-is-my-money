namespace WhereIsMyMoney.Core.Reports;

/// <summary>How many of the chosen tags a transaction needs to have.</summary>
public enum TagMatch
{
    /// <summary>At least one of them.</summary>
    Any,

    /// <summary>Every one of them.</summary>
    All,
}

/// <summary>
/// The tags that a report counts; no tag chosen means all transactions, with or without tags. The tags are the same whatever their order, and a
/// filter without tags is the same whatever the match it was given.
/// </summary>
public sealed record TagFilter
{
    public TagFilter(IEnumerable<Guid> ids, TagMatch match = TagMatch.Any)
    {
        Ids   = ids.ToHashSet();
        Match = Ids.Count == 0 ? TagMatch.Any : match;
    }

    /// <summary>No tag is chosen: every transaction counts.</summary>
    public static TagFilter None { get; } = new([]);

    /// <summary>The chosen tags.</summary>
    public IReadOnlySet<Guid> Ids { get; }

    /// <summary>Whether a transaction needs any or all of the tags; always <see cref="TagMatch.Any"/> when no tag is chosen.</summary>
    public TagMatch Match { get; }

    public bool IsEmpty => Ids.Count == 0;

    public bool Equals(TagFilter? other) => other is not null && Match == other.Match && Ids.SetEquals(other.Ids);

    public override int GetHashCode() => HashCode.Combine(Match, Ids.Aggregate(0, (hash, id) => hash ^ id.GetHashCode()));
}
