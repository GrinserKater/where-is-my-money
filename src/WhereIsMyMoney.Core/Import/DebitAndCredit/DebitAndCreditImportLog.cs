using System.Globalization;
using System.Text;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Core.Import.DebitAndCredit;

/// <summary>
/// The log of an import from Debit&amp;Credit: a plain text file, one per import, that tells what was left out and what was wrong, with
/// the transaction (account, date, amount) and the reason. It is written only when there is something to tell.
/// </summary>
/// <param name="folder">Where the logs are; created when it is needed.</param>
public sealed class DebitAndCreditImportLog(string folder, TimeProvider time)
{
    private const int MaxFilesInOneSecond = 1000;

    /// <summary>The text of the log. Every number and date is written the same in every culture.</summary>
    public static string Format(
        DebitAndCreditSource source, DebitAndCreditImportRequest request, DebitAndCreditImportPlan plan,
        DebitAndCreditImportSummary summary, DateTimeOffset now)
    {
        var text = new StringBuilder();
        text.AppendLine("Import from Debit&Credit");
        text.AppendLine($"Time: {now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}");
        text.AppendLine($"Source: {source.Path}");
        text.AppendLine($"Range: {Range(request.From, request.To)}");
        text.AppendLine($"Accounts: {string.Join(", ", plan.Accounts.Where(a => a.IsSelected).Select(a => $"{a.Source.Name} ({a.Source.CurrencyCode})"))}");
        text.AppendLine($"Imported: {summary.Imported}");
        text.AppendLine($"Already imported: {summary.AlreadyImported}");
        text.AppendLine($"Left out: {summary.Omitted} (transfers: {summary.OmittedTransfers})");
        text.AppendLine($"Errors: {summary.Errors}");
        text.AppendLine(
            $"Created: {summary.NewAccounts} accounts, {summary.NewCategories} categories, " +
            $"{summary.NewCounterparties} payees and payers, {summary.NewTags} tags");

        Section(text, "Left out", plan.Omitted, plan);
        Section(text, "Errors", plan.Errors, plan);
        return text.ToString();
    }

    private static string Range(DateOnly? from, DateOnly? to) => (from, to) switch
    {
        ({ } f, { } t) => $"{Day(f)} to {Day(t)}",
        ({ } f, null)  => $"from {Day(f)}",
        (null, { } t)  => $"to {Day(t)}",
        _              => "all dates",
    };

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static void Section(StringBuilder text, string title, IReadOnlyList<DebitAndCreditIssue> issues, DebitAndCreditImportPlan plan)
    {
        if (issues.Count == 0) return;

        text.AppendLine();
        text.AppendLine($"{title} ({issues.Count}):");
        foreach (var issue in issues)
        {
            var date   = issue.Date?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "-";
            var amount = issue.Amount?.ToString("0.00", CultureInfo.InvariantCulture) ?? "-";
            var reason = issue.Reason;

            // A whole account that cannot be imported (its problem is the reason): say how many transactions that is.
            if (plan.Accounts.FirstOrDefault(a => a.Source.Name == issue.Account && a.Problem == issue.Reason) is { } account)
                reason += $" ({account.TransactionCount} transactions in the range)";

            text.AppendLine($"{issue.Account ?? "-"} | {date} | {amount} | {reason}");
        }
    }

    /// <summary>
    /// Writes the text to a new file named after the time, "DebitAndCredit-20261204-101530.log" ("-2", "-3"... when there is one of that
    /// second already). Returns its path, or the failure when the folder or the file cannot be used.
    /// </summary>
    public Result<string> Write(string text)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var stamp = time.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            for (var number = 1; number <= MaxFilesInOneSecond; number++)
            {
                var path = Path.Combine(folder, number == 1 ? $"DebitAndCredit-{stamp}.log" : $"DebitAndCredit-{stamp}-{number}.log");
                try
                {
                    using var writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false));
                    writer.Write(text);
                    return Result<string>.Success(path);
                }
                catch (IOException) when (File.Exists(path))
                {
                    // the name is taken: try the next one
                }
            }
            return Result<string>.Failure(new IOException("There are too many logs of the same second."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Result<string>.Failure(ex);
        }
    }
}
