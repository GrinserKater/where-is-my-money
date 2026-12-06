namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>Why the database of Debit&amp;Credit could not be read.</summary>
public enum DebitAndCreditSourceError
{
    /// <summary>There is no such file.</summary>
    NotFound,
    /// <summary>The file exists but cannot be opened or read (no permission, a failing disk).</summary>
    Unreadable,
    /// <summary>It is a database, but not of the format that is known (tables or columns are missing).</summary>
    UnknownSchema,
    /// <summary>It is not a database, or it is corrupt.</summary>
    Damaged,
}

/// <summary>A failure to read the database of Debit&amp;Credit, as the layers above Core know it. The message is meant to be shown to the user.</summary>
public class DebitAndCreditSourceException(DebitAndCreditSourceError kind, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public DebitAndCreditSourceError Kind { get; } = kind;
}
