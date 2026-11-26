using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Import;

/// <summary>
/// What an import would do: the transactions it would add and the categories, counterparties and tags it would
/// create for them, or the reasons why it cannot be done.
/// </summary>
public sealed record ImportPlan
{
    /// <summary>An error about the file or the account as a whole; when set, nothing else is filled in.</summary>
    public string? FileError { get; init; }

    /// <summary>The transactions of the correct rows; not stamped with the time of the import yet.</summary>
    public IReadOnlyList<Transaction> Transactions { get; init; } = [];

    /// <summary>The categories to create, a parent before its subcategories.</summary>
    public IReadOnlyList<Category> NewCategories { get; init; } = [];

    /// <summary>The same categories as "Parent > Child" (or just "Name" for a main category), in the same order.</summary>
    public IReadOnlyList<string> NewCategoryPaths { get; init; } = [];

    public IReadOnlyList<Counterparty> NewCounterparties { get; init; } = [];
    public IReadOnlyList<Tag>          NewTags           { get; init; } = [];

    public IReadOnlyList<ImportIssue> Errors   { get; init; } = [];
    public IReadOnlyList<ImportIssue> Warnings { get; init; } = [];

    public int       IncomeCount  { get; init; }
    public int       ExpenseCount { get; init; }

    /// <summary>The earliest and the latest date of the correct rows, as written in the file.</summary>
    public DateTime? FirstDate    { get; init; }
    public DateTime? LastDate     { get; init; }

    public bool HasErrors => FileError is not null || Errors.Count > 0;
}
