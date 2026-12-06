using WhereIsMyMoney.Persistence.Exceptions;

namespace WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

/// <summary>Why the database of Debit&amp;Credit could not be read.</summary>
public enum DebitAndCreditErrorKind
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

/// <summary>A failure to read the database of Debit&amp;Credit. The message is meant to be shown to the user.</summary>
public class DebitAndCreditException(DebitAndCreditErrorKind kind, string message, Exception? inner = null)
    : PersistenceException(message, inner)
{
    public DebitAndCreditErrorKind Kind { get; } = kind;
}
