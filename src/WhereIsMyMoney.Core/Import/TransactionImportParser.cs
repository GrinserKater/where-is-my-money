using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Import;

/// <summary>
/// Reads the text of an import file: a JSON array of transactions. It checks the syntax and the format of every
/// value and reports everything it finds, with the position of the transaction; it does not check anything that
/// depends on the account, the currencies or the data that already exist (that is up to the planner).
/// </summary>
public static class TransactionImportParser
{
    private static readonly string[] KnownProperties =
    [
        "Type", "Timestamp", "Total", "TransactionCurrency", "AccountCurrency", "Ratio",
        "Category", "Tags", "Counterparty", "Description", "Note", "Color",
    ];

    /// <summary>
    /// "2026-03-14 09:30", with seconds and a fraction of a second if wanted, the date and the time separated by a space
    /// or by "T"; ISO 8601 (with "T") may also end with a time zone: Z or an offset such as +01:00.
    /// </summary>
    private static readonly Regex TimestampPattern = new(
        @"^(?<date>[0-9]{4}-[0-9]{2}-[0-9]{2})(?<separator>[ T])(?<time>[0-9]{2}:[0-9]{2})" +
        @"(?::(?<seconds>[0-9]{2})(?:\.[0-9]{1,9})?)?" +
        @"(?<zone>Z|[+-](?<zoneHours>[0-9]{2}):(?<zoneMinutes>[0-9]{2}))?$",
        RegexOptions.CultureInvariant);

    public static ParsedImportFile Parse(string? json)
    {
        json = json?.TrimStart('\uFEFF');
        if (string.IsNullOrWhiteSpace(json))
            return ParsedImportFile.Failed("The text is empty.");

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            var where = ex.LineNumber is { } line
                ? $" (line {line + 1}, position {(ex.BytePositionInLine ?? 0) + 1})"
                : string.Empty;
            return ParsedImportFile.Failed($"The text is not valid JSON{where}.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Array)
                return ParsedImportFile.Failed("The JSON must contain an array of transactions.");
            if (root.GetArrayLength() == 0)
                return ParsedImportFile.Failed("The JSON contains no transactions.");

            var rows = new List<ImportRow>();
            var number = 0;
            foreach (var element in root.EnumerateArray())
                rows.Add(ParseRow(++number, element));
            return new ParsedImportFile(null, rows);
        }
    }

    private static ImportRow ParseRow(int number, JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return new ImportRow
            {
                Number = number,
                Errors = [new ImportIssue(number, null, "The transaction must be a JSON object.")],
            };

        var reader = new RowReader(number);
        reader.ReadProperties(element);

        var type      = reader.Type();
        var timestamp = reader.Timestamp();

        return new ImportRow
        {
            Number              = number,
            Type                = type,
            Timestamp           = timestamp,
            Total               = reader.Number("Total", required: true),
            TransactionCurrency = reader.Text("TransactionCurrency", required: true),
            AccountCurrency     = reader.Text("AccountCurrency", required: true),
            Ratio               = reader.Number("Ratio", required: false),
            Category            = reader.Text("Category", required: false),
            Tags                = reader.Tags(),
            Counterparty        = reader.Text("Counterparty", required: false),
            Description         = reader.Text("Description", required: false),
            Note                = reader.Text("Note", required: false),
            Color               = reader.Text("Color", required: false),
            Errors              = reader.Errors,
            Warnings            = reader.Warnings,
        };
    }

    /// <summary>Reads the values of one transaction and collects what is wrong with them.</summary>
    private sealed class RowReader(int row)
    {
        private readonly Dictionary<string, JsonElement> _properties = new(StringComparer.Ordinal);
        private readonly List<ImportIssue> _errors   = [];
        private readonly List<ImportIssue> _warnings = [];

        public IReadOnlyList<ImportIssue> Errors   => _errors;
        public IReadOnlyList<ImportIssue> Warnings => _warnings;

        /// <summary>Matches the names without regard to the case; a name given twice, however it is spelled, is an error.</summary>
        public void ReadProperties(JsonElement element)
        {
            var warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                var known = KnownProperties.FirstOrDefault(
                    k => string.Equals(k, property.Name, StringComparison.OrdinalIgnoreCase));
                if (known is null)
                {
                    if (warned.Add(property.Name))
                        _warnings.Add(new ImportIssue(row, property.Name, $"The unknown property \"{property.Name}\" is ignored."));
                }
                else if (!_properties.TryAdd(known, property.Value))
                {
                    _errors.Add(new ImportIssue(row, known, $"The property \"{known}\" is given more than once."));
                }
            }
        }

        public TransactionType? Type()
        {
            var text = Text("Type", required: true);
            if (text is null) return null;
            if (string.Equals(text, "Income", StringComparison.OrdinalIgnoreCase))  return TransactionType.Income;
            if (string.Equals(text, "Expense", StringComparison.OrdinalIgnoreCase)) return TransactionType.Expense;
            _errors.Add(new ImportIssue(row, "Type", $"Type must be \"Income\" or \"Expense\", not \"{text}\"."));
            return null;
        }

        public DateTime? Timestamp()
        {
            var text = Text("Timestamp", required: true);
            if (text is null) return null;

            var match = TimestampPattern.Match(text);
            if (match.Success && IsValid(match, out var value))
            {
                if (match.Groups["zone"].Success)
                    _warnings.Add(new ImportIssue(row, "Timestamp",
                        "The time zone is ignored: the date and the time are used as written."));
                return value;
            }

            _errors.Add(new ImportIssue(row, "Timestamp",
                $"Timestamp must be a date and a time such as \"2026-03-14 09:30\" or \"2026-03-14T09:30:00\", not \"{text}\"."));
            return null;
        }

        /// <summary>Whether the date, the time and the zone exist; the value is the date and the time without the seconds.</summary>
        private static bool IsValid(Match match, out DateTime value)
        {
            value = default;
            var zoned = match.Groups["zone"].Success;
            if (zoned && match.Groups["separator"].Value != "T") return false;
            if (match.Groups["seconds"].Success && int.Parse(match.Groups["seconds"].Value, CultureInfo.InvariantCulture) > 59)
                return false;
            if (zoned && match.Groups["zoneHours"].Success
                && (int.Parse(match.Groups["zoneHours"].Value, CultureInfo.InvariantCulture) > 14
                    || int.Parse(match.Groups["zoneMinutes"].Value, CultureInfo.InvariantCulture) > 59))
                return false;

            return DateTime.TryParseExact(
                $"{match.Groups["date"].Value} {match.Groups["time"].Value}", "yyyy-MM-dd HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
        }

        /// <summary>A text: trimmed, and an empty one counts as not given.</summary>
        public string? Text(string field, bool required)
        {
            if (!_properties.TryGetValue(field, out var value) || value.ValueKind == JsonValueKind.Null)
                return Missing(field, required);

            if (value.ValueKind != JsonValueKind.String)
            {
                _errors.Add(new ImportIssue(row, field, $"{field} must be a text."));
                return null;
            }

            var text = value.GetString()!.Trim();
            return text.Length == 0 ? Missing(field, required) : text;
        }

        /// <summary>A number written as a JSON number or as a text with "." as the decimal separator.</summary>
        public decimal? Number(string field, bool required)
        {
            if (!_properties.TryGetValue(field, out var value) || value.ValueKind == JsonValueKind.Null)
                return MissingNumber(field, required);

            switch (value.ValueKind)
            {
                case JsonValueKind.Number:
                    if (value.TryGetDecimal(out var number)) return number;
                    _errors.Add(new ImportIssue(row, field, $"{field} is too large or too small."));
                    return null;

                case JsonValueKind.String:
                    var text = value.GetString()!.Trim();
                    if (text.Length == 0) return MissingNumber(field, required);
                    if (decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                            CultureInfo.InvariantCulture, out var parsed))
                        return parsed;
                    _errors.Add(new ImportIssue(row, field, $"{field} must be a number (use \".\" as the decimal separator), not \"{text}\"."));
                    return null;

                default:
                    _errors.Add(new ImportIssue(row, field, $"{field} must be a number."));
                    return null;
            }
        }

        /// <summary>The tags: an array of texts; empty ones are left out.</summary>
        public IReadOnlyList<string> Tags()
        {
            if (!_properties.TryGetValue("Tags", out var value) || value.ValueKind == JsonValueKind.Null)
                return [];

            if (value.ValueKind != JsonValueKind.Array)
            {
                _errors.Add(new ImportIssue(row, "Tags", "Tags must be an array of texts."));
                return [];
            }

            var tags = new List<string>();
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    _errors.Add(new ImportIssue(row, "Tags", "Every tag must be a text."));
                    return [];
                }
                var tag = item.GetString()!.Trim();
                if (tag.Length > 0) tags.Add(tag);
            }
            return tags;
        }

        private string? Missing(string field, bool required)
        {
            if (required) _errors.Add(new ImportIssue(row, field, $"{field} is required."));
            return null;
        }

        private decimal? MissingNumber(string field, bool required)
        {
            Missing(field, required);
            return null;
        }
    }
}
