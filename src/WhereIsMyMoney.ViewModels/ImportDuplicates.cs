using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// Finds the transactions of an import that look already imported: the account has one with the same moment (to the minute), type, amount and
/// currency. The format of an import has no id of its own, so this is a guess, and it is only said in the preview; the import is not stopped
/// (two coffees for the same price in one minute can be real).
/// </summary>
public static class ImportDuplicates
{
    private const string Same = "the same date and time, type, amount and currency";

    /// <summary>How many of the planned transactions look like one that the account already has.</summary>
    public static int Count(IReadOnlyList<Transaction> planned, IReadOnlyList<Transaction> existing)
    {
        var known = existing.Select(KeyOf).ToHashSet();
        return planned.Count(t => known.Contains(KeyOf(t)));
    }

    /// <summary>What the preview says about it; null when none of them looks already imported.</summary>
    public static string? Warning(int count, int total) => count switch
    {
        <= 0                        => null,
        _ when total == 1           => $"The transaction looks already imported ({Same}).",
        _ when count == total       => $"All {total} transactions look already imported ({Same}).",
        1                           => $"1 of the {total} transactions looks already imported ({Same}).",
        _                           => $"{count} of the {total} transactions look already imported ({Same}).",
    };

    /// <summary>What the preview says when the transactions of the account could not be read, so that nothing could be compared.</summary>
    public const string NotChecked = "The existing transactions could not be read, so it was not checked whether these were already imported.";

    private static (long Minute, TransactionType Type, decimal Amount, string Currency) KeyOf(Transaction t) =>
        (t.TransactionDate.UtcDateTime.Ticks / TimeSpan.TicksPerMinute, t.Type, t.Amount, t.Currency.Code.ToUpperInvariant());
}
