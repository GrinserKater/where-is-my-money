using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>
/// What a transaction row shows as text, decided in one place. By default the category and the counterparty come
/// first ("Category, Counterparty", the counterparty dimmed) and the description follows as a dimmed second line;
/// a transaction with neither shows its description as the main text. A transfer shows its description.
/// A later setting can choose what a row shows by changing only this class.
/// </summary>
/// <param name="MainLead">The first part of the main line, in the normal colour.</param>
/// <param name="MainTrail">The rest of the main line, dimmed (including its leading separator).</param>
/// <param name="DetailLine">A dimmed second line.</param>
public sealed record TransactionRowContent(string? MainLead, string? MainTrail, string? DetailLine)
{
    public const string CounterpartySeparator = ", ";
    public const string CategoryPathSeparator = " › ";

    public bool HasMainText   => MainLead is not null;
    public bool HasDetailLine => DetailLine is not null;

    /// <summary>The category as shown on a row: "Parent › Child", or just the name for a top-level category.</summary>
    public static string CategoryPath(string name, string? parentName) =>
        string.IsNullOrWhiteSpace(parentName) ? name : $"{parentName}{CategoryPathSeparator}{name}";

    public static TransactionRowContent For(Transaction transaction, string? categoryPath, string? counterpartyName)
    {
        var description = Clean(transaction.Description);

        if (transaction.Type == TransactionType.Transfer)
            return new TransactionRowContent(description, null, null);

        var category     = Clean(categoryPath);
        var counterparty = Clean(counterpartyName);

        if (category is null && counterparty is null)
            return new TransactionRowContent(description, null, null);

        return category is not null && counterparty is not null
            ? new TransactionRowContent(category, CounterpartySeparator + counterparty, description)
            : new TransactionRowContent(category ?? counterparty, null, description);
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
