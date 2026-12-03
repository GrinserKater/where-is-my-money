using Microsoft.Data.Sqlite;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

/// <summary>
/// Reads the database of Debit&amp;Credit (a Core Data store in SQLite, the tables "Z..."). The original is opened read-only and is
/// never changed: nothing is written, no log is applied or checkpointed, no file is created or removed, and no connection is
/// left open (so that the application that owns the database closes it as it would alone). The data is read in one
/// transaction of the read, so it is consistent even when Debit&amp;Credit is writing at the same time.
/// </summary>
public class DebitAndCreditReader
{
    private const string TransactionTable = "ZTRANSACTION";

    private static readonly DateTimeOffset Epoch = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>About 1584 years each way; a date further away cannot be a date of a transaction, and does not fit a <see cref="DateTimeOffset"/>.</summary>
    private const double MaxSeconds = 5e10;

    /// <summary>The tables and the columns that are read; the database must have all of them.</summary>
    private static readonly (string Table, string[] Columns)[] RequiredSchema =
    [
        ("ZCURRENCY", ["Z_PK", "ZCODE"]),
        ("ZACCOUNT", ["Z_PK", "ZNAME", "ZCURRENCY", "ZHIDDEN", "ZDELETED_LOCALLY", "ZRECORDNAME"]),
        ("ZTRANSACTION_CATEGORY", ["Z_PK", "ZNAME", "ZPARENT"]),
        ("ZTRANSACTION_PAYEE", ["Z_PK", "ZNAME"]),
        ("ZTRANSACTION_TAG", ["Z_PK", "ZNAME"]),
        ("ZTRANSACTION_DESCRIPTION", ["Z_PK", "ZNAME"]),
        (TransactionTable,
        [
            "Z_PK", "ZTYPE", "ZACCOUNT", "ZCATEGORY", "ZTRANSACTION_DESCRIPTION", "ZTRANSACTION_PAYEE", "ZTRANSACTION_TAG",
            "ZREFERENCED_TRANSACTION", "ZDATE", "ZAMOUNT", "ZNOTES", "ZRECORDNAME", "ZUPCOMING", "ZDELETEAFTERDATE",
        ]),
    ];

    internal static DebitAndCreditException NotFound(string path) =>
        new(DebitAndCreditErrorKind.NotFound, $"The Debit&Credit database was not found: {path}");

    /// <summary>The steps of a reading that the tests can stop at: a change of the database made there shows what the reading is safe against.</summary>
    internal const string StepImmutableReadDone = "immutable-read-done";
    internal const string StepAccountsRead      = "accounts-read";

    private readonly Action<string>? _onStep;

    public DebitAndCreditReader()
    {
    }

    /// <param name="onStep">Called at the steps of a reading, with the name of the step (for the tests).</param>
    internal DebitAndCreditReader(Action<string>? onStep) => _onStep = onStep;

    /// <summary>
    /// Opens the database for reading only, without creating it and without a pool (the connection is really closed when it is
    /// disposed). Throws a <see cref="SqliteException"/> when it cannot be opened.
    /// </summary>
    /// <param name="immutable">
    /// Declares that nobody changes the file meanwhile, so that SQLite uses no log, no shared memory and no locks, and creates no
    /// file. The log of a database that is open elsewhere is then not seen: use it only when the database has no log.
    /// </param>
    public static SqliteConnection OpenReadOnly(string path, bool immutable = false)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = immutable ? ImmutableUri(path) : path,
            Mode       = SqliteOpenMode.ReadOnly,
            Pooling    = false,
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The name of the file as an address with the option "immutable". Every character that has a meaning in an address (a space,
    /// "%", "#", "?", "/") is escaped; SQLite decodes them back.
    /// </summary>
    private static string ImmutableUri(string path) =>
        $"file:{Uri.EscapeDataString(Path.GetFullPath(path))}?immutable=1";

    /// <summary>
    /// The state of the files of a database that tells whether somebody has it open: the size and the time of the last write of
    /// the database file, and whether the log or the shared memory file (which exist only while it is open, or after a crash) are there.
    /// </summary>
    private readonly record struct FileState(long Length, DateTime LastWriteUtc, bool HasLog)
    {
        public static FileState Of(string path)
        {
            var file = new FileInfo(path);
            return new FileState(file.Length, file.LastWriteTimeUtc, File.Exists(path + "-wal") || File.Exists(path + "-shm"));
        }
    }

    /// <summary>
    /// Reads the accounts and the transactions of the database at <paramref name="databasePath"/>. When nobody has the database
    /// open (it has no log), it is read as it lies: the usual way of reading a database in the WAL mode would create the files of
    /// the log in the folder of the application that owns it. If the file changes meanwhile (that application was started), the
    /// reading is repeated the usual way, and then sees the log.
    /// </summary>
    public Result<DebitAndCreditData> Read(string databasePath)
    {
        if (!File.Exists(databasePath))
            return Result<DebitAndCreditData>.Failure(NotFound(databasePath));

        var before = FileState.Of(databasePath);
        if (!before.HasLog)
        {
            var result = TryRead(databasePath, immutable: true);
            _onStep?.Invoke(StepImmutableReadDone);
            if (FileState.Of(databasePath) == before)
                return result;
        }

        return TryRead(databasePath, immutable: false);
    }

    private Result<DebitAndCreditData> TryRead(string databasePath, bool immutable)
    {
        try
        {
            using var connection  = OpenReadOnly(databasePath, immutable);
            using var transaction = connection.BeginTransaction();   // one snapshot for all the queries
            CheckSchema(connection);
            return Result<DebitAndCreditData>.Success(ReadData(connection));
        }
        catch (DebitAndCreditException ex)
        {
            return Result<DebitAndCreditData>.Failure(ex);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is 26 or 11)   // SQLITE_NOTADB, SQLITE_CORRUPT
        {
            return Result<DebitAndCreditData>.Failure(new DebitAndCreditException(
                DebitAndCreditErrorKind.Damaged, "The Debit&Credit database is damaged or is not a database.", ex));
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or FormatException)
        {
            return Result<DebitAndCreditData>.Failure(new DebitAndCreditException(
                DebitAndCreditErrorKind.Unreadable, $"The Debit&Credit database could not be read: {ex.Message}", ex));
        }
    }

    // ── The schema ──────────────────────────────────────────────────────────────

    private static void CheckSchema(SqliteConnection connection)
    {
        var problems = new List<string>();
        foreach (var (table, columns) in RequiredSchema)
        {
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = Execute(connection, $"SELECT name FROM pragma_table_info('{table}')"))
                while (reader.Read())
                    existing.Add(reader.GetString(0));

            if (existing.Count == 0)
                problems.Add($"the table {table} is missing");
            else
                problems.AddRange(columns.Where(c => !existing.Contains(c)).Select(c => $"the table {table} has no column {c}"));
        }

        if (problems.Count > 0)
            throw new DebitAndCreditException(
                DebitAndCreditErrorKind.UnknownSchema,
                $"The Debit&Credit database has a format that is not known: {string.Join("; ", problems)}.");
    }

    // ── The data ────────────────────────────────────────────────────────────────

    private DebitAndCreditData ReadData(SqliteConnection connection)
    {
        var skipped = new List<string>();
        var (accounts, accountIds, deletedAccounts) = ReadAccounts(connection, skipped);
        _onStep?.Invoke(StepAccountsRead);
        var categories   = ReadCategories(connection);
        var payees       = ReadNames(connection, "ZTRANSACTION_PAYEE");
        var tags         = ReadNames(connection, "ZTRANSACTION_TAG");
        var descriptions = ReadNames(connection, "ZTRANSACTION_DESCRIPTION");
        var paths        = new Dictionary<long, IReadOnlyList<string>>();

        var transactions = new List<DebitAndCreditTransaction>();
        using var reader = Execute(connection,
            "SELECT t.Z_PK, t.ZRECORDNAME, t.ZTYPE, t.ZACCOUNT, t.ZCATEGORY, t.ZTRANSACTION_DESCRIPTION, t.ZTRANSACTION_PAYEE, " +
            "t.ZTRANSACTION_TAG, r.ZRECORDNAME, t.ZDATE, t.ZAMOUNT, t.ZNOTES, t.ZUPCOMING, t.ZDELETEAFTERDATE " +
            $"FROM {TransactionTable} t LEFT JOIN {TransactionTable} r ON r.Z_PK = t.ZREFERENCED_TRANSACTION ORDER BY t.Z_PK");
        while (reader.Read())
        {
            var pk = reader.GetInt64(0);
            if (!reader.IsDBNull(13)) continue;                                 // marked as deleted
            var account = Integer(reader, 3);
            if (account is { } deleted && deletedAccounts.Contains(deleted)) continue;   // its account is deleted

            var id = Text(reader, 1);
            string? problem = string.IsNullOrEmpty(id) ? "no id"
                : account is not { } known || !accountIds.ContainsKey(known) ? "unknown account"
                : null;

            DateTimeOffset date = default;
            decimal amount = 0;
            if (problem is null)
            {
                if (reader.IsDBNull(9)) problem = "no date";
                else if (Date(reader.GetValue(9)) is { } d) date = d;
                else problem = "unreadable date";
            }
            if (problem is null)
            {
                if (reader.IsDBNull(10)) problem = "no amount";
                else if (Amount(reader.GetValue(10)) is { } a) amount = a;
                else problem = "unreadable amount";
            }
            if (problem is not null)
            {
                skipped.Add($"Transaction #{pk}: {problem}");
                continue;
            }

            var category = Integer(reader, 4);
            transactions.Add(new DebitAndCreditTransaction(
                Id:                  id!,
                AccountId:           accountIds[account!.Value],
                Type:                Integer(reader, 2) switch
                {
                    0 => DebitAndCreditTransactionType.Expense,
                    1 => DebitAndCreditTransactionType.Income,
                    2 => DebitAndCreditTransactionType.Transfer,
                    _ => DebitAndCreditTransactionType.Unknown,
                },
                Amount:              amount,
                Date:                date,
                CategoryPath:        category is { } c ? CategoryPath(c, categories, paths) : [],
                Payee:               Lookup(payees, Integer(reader, 6)),
                Description:         Lookup(descriptions, Integer(reader, 5)),
                Notes:               Text(reader, 11),
                Tag:                 Lookup(tags, Integer(reader, 7)),
                LinkedTransactionId: Text(reader, 8),
                IsUpcoming:          Flag(reader, 12)));
        }

        return new DebitAndCreditData(accounts, transactions, skipped);
    }

    private static (List<DebitAndCreditAccount> Accounts, Dictionary<long, string> Ids, HashSet<long> Deleted) ReadAccounts(
        SqliteConnection connection, List<string> skipped)
    {
        var accounts = new List<DebitAndCreditAccount>();
        var ids      = new Dictionary<long, string>();
        var deleted  = new HashSet<long>();

        using var reader = Execute(connection,
            "SELECT a.Z_PK, a.ZRECORDNAME, a.ZNAME, c.ZCODE, a.ZHIDDEN, a.ZDELETED_LOCALLY " +
            "FROM ZACCOUNT a LEFT JOIN ZCURRENCY c ON c.Z_PK = a.ZCURRENCY ORDER BY a.Z_PK");
        while (reader.Read())
        {
            var pk = reader.GetInt64(0);
            if (Flag(reader, 5))
            {
                deleted.Add(pk);
                continue;
            }

            var id = Text(reader, 1);
            var name = Text(reader, 2);
            var currency = Text(reader, 3);
            var problem = string.IsNullOrEmpty(id) ? "no id" : string.IsNullOrEmpty(name) ? "no name" : string.IsNullOrEmpty(currency) ? "no currency" : null;
            if (problem is not null)
            {
                skipped.Add($"Account #{pk}: {problem}");
                continue;
            }

            accounts.Add(new DebitAndCreditAccount(id!, name!, currency!, Flag(reader, 4)));
            ids[pk] = id!;
        }
        return (accounts, ids, deleted);
    }

    private static Dictionary<long, (string Name, long? Parent)> ReadCategories(SqliteConnection connection)
    {
        var categories = new Dictionary<long, (string, long?)>();
        using var reader = Execute(connection, "SELECT Z_PK, ZNAME, ZPARENT FROM ZTRANSACTION_CATEGORY");
        while (reader.Read())
            categories[reader.GetInt64(0)] = (Text(reader, 1) ?? string.Empty, Integer(reader, 2));
        return categories;
    }

    private static Dictionary<long, string> ReadNames(SqliteConnection connection, string table)
    {
        var names = new Dictionary<long, string>();
        using var reader = Execute(connection, $"SELECT Z_PK, ZNAME FROM {table}");
        while (reader.Read())
            if (Text(reader, 1) is { } name)
                names[reader.GetInt64(0)] = name;
        return names;
    }

    /// <summary>The names from the root category to <paramref name="pk"/>; a loop in the data ends where it closes.</summary>
    private static IReadOnlyList<string> CategoryPath(
        long pk, Dictionary<long, (string Name, long? Parent)> categories, Dictionary<long, IReadOnlyList<string>> cache)
    {
        if (cache.TryGetValue(pk, out var known)) return known;

        var path = new List<string>();
        var seen = new HashSet<long>();
        for (long? current = pk; current is { } id && seen.Add(id) && categories.TryGetValue(id, out var category); current = category.Parent)
            path.Add(category.Name);
        path.Reverse();
        return cache[pk] = path;
    }

    // ── Single values ───────────────────────────────────────────────────────────

    /// <summary>The reader owns the statement; the command is not disposed here, the statement belongs to the reader.</summary>
    private static SqliteDataReader Execute(SqliteConnection connection, string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteReader();
    }

    private static string? Text(SqliteDataReader reader, int index) => reader.IsDBNull(index) ? null : reader.GetString(index);

    private static long? Integer(SqliteDataReader reader, int index) =>
        reader.IsDBNull(index) ? null : Convert.ToInt64(reader.GetValue(index));

    private static bool Flag(SqliteDataReader reader, int index) => Integer(reader, index) is { } value && value != 0;

    private static string? Lookup(Dictionary<long, string> names, long? pk) =>
        pk is { } key && names.TryGetValue(key, out var name) ? name : null;

    /// <summary>The column holds integers and reals; a real is rounded to 2 decimal places (it carries the noise of the floating point).</summary>
    private static decimal? Amount(object value) => value switch
    {
        long whole                                    => whole,
        double real when double.IsFinite(real) && Math.Abs(real) < 1e15 => Math.Round((decimal)real, 2, MidpointRounding.AwayFromZero),
        _                                             => null,
    };

    /// <summary>The seconds since 2001-01-01 UTC, in an integer or a real.</summary>
    private static DateTimeOffset? Date(object value)
    {
        var seconds = value switch { long whole => whole, double real => real, _ => double.NaN };
        return Math.Abs(seconds) < MaxSeconds ? Epoch.AddSeconds(seconds) : null;
    }
}
