namespace WhereIsMyMoney.Core.Import;

/// <summary>The result of reading an import file: either an error about the file as a whole, or its transactions.</summary>
public sealed record ParsedImportFile(string? FileError, IReadOnlyList<ImportRow> Rows)
{
    public static ParsedImportFile Failed(string message) => new(message, []);

    /// <summary>The errors of the transactions (not the error of the file itself), in the order of the file.</summary>
    public IReadOnlyList<ImportIssue> Errors => Rows.SelectMany(r => r.Errors).ToList();

    public IReadOnlyList<ImportIssue> Warnings => Rows.SelectMany(r => r.Warnings).ToList();

    public bool HasErrors => FileError is not null || Rows.Any(r => r.Errors.Count > 0);
}
