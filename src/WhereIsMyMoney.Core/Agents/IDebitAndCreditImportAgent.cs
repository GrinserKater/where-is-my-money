using WhereIsMyMoney.Core.Import.DebitAndCredit;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Agents;

public interface IDebitAndCreditImportAgent
{
    /// <summary>
    /// Reads the database of Debit&amp;Credit (the live one, or the file at <paramref name="path"/>) and what exists in WIMM. The
    /// database is only read, never changed. A failure to read it is a <c>DebitAndCreditSourceException</c> that says why.
    /// </summary>
    Task<Result<DebitAndCreditSource>> ReadAsync(string? path = null);

    /// <summary>The preview of an import: nothing is stored.</summary>
    DebitAndCreditImportPlan Plan(DebitAndCreditSource source, DebitAndCreditImportRequest request);

    /// <summary>
    /// Imports what <see cref="Plan"/> shows for the same source and request: the correct transactions are stored in one save (all
    /// or nothing), the others are left out and reported, and a log is written when there is anything to tell.
    /// </summary>
    Task<Result<DebitAndCreditImportSummary>> ImportAsync(DebitAndCreditSource source, DebitAndCreditImportRequest request);
}
