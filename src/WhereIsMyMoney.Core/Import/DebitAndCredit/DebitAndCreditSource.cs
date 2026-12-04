using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>
/// What an import window works with: the database of Debit&amp;Credit as it was read, and what existed in WIMM at that time. It is
/// planned against many times (when the selection or the range changes) and finally imported.
/// </summary>
/// <param name="Path">The file that was read.</param>
/// <param name="DefaultChoices">What every account of Debit&amp;Credit becomes by default, by its id there.</param>
public sealed record DebitAndCreditSource(
    string Path,
    DebitAndCreditData Data,
    DebitAndCreditImportContext Context,
    IReadOnlyDictionary<string, AccountChoice> DefaultChoices);
