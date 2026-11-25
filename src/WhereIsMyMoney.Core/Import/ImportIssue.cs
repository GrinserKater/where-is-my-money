namespace WhereIsMyMoney.Core.Import;

/// <summary>A problem (or a warning) found in one transaction of an import file.</summary>
/// <param name="Row">The position of the transaction in the file, counted from 1.</param>
/// <param name="Field">The property of the transaction, or null when the whole transaction is meant.</param>
/// <param name="Message">What is wrong, in words the user can act on.</param>
public sealed record ImportIssue(int Row, string? Field, string Message);
