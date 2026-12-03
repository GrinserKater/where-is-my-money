using Microsoft.Data.Sqlite;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>
/// A synthetic database in the format of Debit&amp;Credit (Core Data: the tables and columns of the real one that are read), written
/// in the WAL mode as the real one is. The writer connection stays open (as D&amp;C does while it runs) until
/// <see cref="CloseWriter"/>; what it has written then lives in the "-wal" file. No real data is used anywhere.
/// </summary>
public sealed class DebitAndCreditTestDatabase : IDisposable
{
    public static readonly DateTimeOffset Epoch = new(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private SqliteConnection? _writer;

    public string Folder { get; } = Directory.CreateTempSubdirectory("wimm-dc-").FullName;
    public string Path   => System.IO.Path.Combine(Folder, "DebitAndCreditDatabase.sqlite");

    public DebitAndCreditTestDatabase(string? schema = null)
    {
        ReopenWriter();
        Run("PRAGMA journal_mode=WAL");
        Run(schema ?? Schema);
    }

    public void Dispose()
    {
        CloseWriter();
        try { Directory.Delete(Folder, recursive: true); } catch (IOException) { }
    }

    /// <summary>Opens the writer again (D&amp;C being started), after <see cref="CloseWriter"/> or in place of the open one.</summary>
    public void ReopenWriter()
    {
        _writer?.Dispose();
        _writer = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path, Pooling = false, Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString());
        _writer.Open();
    }

    /// <summary>Closes the writer: SQLite then writes the log into the database file and removes the "-wal" and "-shm" files.</summary>
    public void CloseWriter()
    {
        _writer?.Dispose();
        _writer = null;
    }

    public static double Seconds(DateTimeOffset utc) => (utc - Epoch).TotalSeconds;

    public const string Schema = """
        CREATE TABLE ZCURRENCY (Z_PK INTEGER PRIMARY KEY, Z_ENT INTEGER, Z_OPT INTEGER, ZCODE VARCHAR);
        CREATE TABLE ZACCOUNT (Z_PK INTEGER PRIMARY KEY, Z_ENT INTEGER, Z_OPT INTEGER, ZNAME VARCHAR, ZCURRENCY INTEGER,
                               ZHIDDEN INTEGER, ZDELETED_LOCALLY INTEGER, ZICONNAME VARCHAR, ZRECORDNAME VARCHAR);
        CREATE TABLE ZTRANSACTION_CATEGORY (Z_PK INTEGER PRIMARY KEY, Z_ENT INTEGER, Z_OPT INTEGER, ZNAME VARCHAR, ZPARENT INTEGER);
        CREATE TABLE ZTRANSACTION_PAYEE (Z_PK INTEGER PRIMARY KEY, Z_ENT INTEGER, Z_OPT INTEGER, ZNAME VARCHAR);
        CREATE TABLE ZTRANSACTION_TAG (Z_PK INTEGER PRIMARY KEY, Z_ENT INTEGER, Z_OPT INTEGER, ZNAME VARCHAR);
        CREATE TABLE ZTRANSACTION_DESCRIPTION (Z_PK INTEGER PRIMARY KEY, Z_ENT INTEGER, Z_OPT INTEGER, ZNAME VARCHAR);
        CREATE TABLE ZTRANSACTION (Z_PK INTEGER PRIMARY KEY, Z_ENT INTEGER, Z_OPT INTEGER, ZTYPE INTEGER, ZACCOUNT INTEGER,
                                   ZCATEGORY INTEGER, ZTRANSACTION_DESCRIPTION INTEGER, ZTRANSACTION_PAYEE INTEGER,
                                   ZTRANSACTION_TAG INTEGER, ZREFERENCED_TRANSACTION INTEGER, ZDATE TIMESTAMP, ZDAY INTEGER,
                                   ZAMOUNT, ZNOTES VARCHAR, ZRECORDNAME VARCHAR, ZUPCOMING INTEGER, ZPENDING INTEGER,
                                   ZDELETEAFTERDATE TIMESTAMP);
        """;

    // ── Writing ─────────────────────────────────────────────────────────────────

    public void Run(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = _writer!.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private long Insert(string sql, params (string Name, object? Value)[] parameters)
    {
        Run(sql, parameters);
        using var command = _writer!.CreateCommand();
        command.CommandText = "SELECT last_insert_rowid()";
        return (long)command.ExecuteScalar()!;
    }

    public long AddAccount(string name, string currency = "EUR", bool hidden = false, bool deletedLocally = false, string? uuid = null)
    {
        var currencyPk = Insert("INSERT INTO ZCURRENCY (ZCODE) VALUES ($c)", ("$c", currency));
        return Insert(
            "INSERT INTO ZACCOUNT (ZNAME, ZCURRENCY, ZHIDDEN, ZDELETED_LOCALLY, ZRECORDNAME) VALUES ($n, $c, $h, $d, $u)",
            ("$n", name), ("$c", currencyPk), ("$h", hidden ? 1 : 0), ("$d", deletedLocally ? 1 : 0),
            ("$u", uuid ?? Guid.NewGuid().ToString()));
    }

    public long AddCategory(string name, long? parent = null) =>
        Insert("INSERT INTO ZTRANSACTION_CATEGORY (ZNAME, ZPARENT) VALUES ($n, $p)", ("$n", name), ("$p", parent));

    public long AddPayee(string name)       => Insert("INSERT INTO ZTRANSACTION_PAYEE (ZNAME) VALUES ($n)", ("$n", name));
    public long AddTag(string name)         => Insert("INSERT INTO ZTRANSACTION_TAG (ZNAME) VALUES ($n)", ("$n", name));
    public long AddDescription(string name) => Insert("INSERT INTO ZTRANSACTION_DESCRIPTION (ZNAME) VALUES ($n)", ("$n", name));

    /// <summary>Adds a transaction; <paramref name="amount"/> is stored as given (a long as an integer, a double as a real), as D&amp;C does.</summary>
    public long AddTransaction(
        long account, int type, object? amount, double? date = 0, long? category = null, long? description = null,
        long? payee = null, long? tag = null, long? referenced = null, string? notes = null, string? uuid = "generate",
        bool upcoming = false, double? deleteAfter = null) =>
        Insert(
            "INSERT INTO ZTRANSACTION (ZTYPE, ZACCOUNT, ZCATEGORY, ZTRANSACTION_DESCRIPTION, ZTRANSACTION_PAYEE, ZTRANSACTION_TAG, " +
            "ZREFERENCED_TRANSACTION, ZDATE, ZAMOUNT, ZNOTES, ZRECORDNAME, ZUPCOMING, ZDELETEAFTERDATE) " +
            "VALUES ($type, $acc, $cat, $desc, $payee, $tag, $ref, $date, $amount, $notes, $uuid, $up, $del)",
            ("$type", type), ("$acc", account), ("$cat", category), ("$desc", description), ("$payee", payee), ("$tag", tag),
            ("$ref", referenced), ("$date", date), ("$amount", amount), ("$notes", notes),
            ("$uuid", uuid == "generate" ? Guid.NewGuid().ToString() : uuid), ("$up", upcoming ? 1 : 0), ("$del", deleteAfter));

    public void Link(long first, long second)
    {
        Run("UPDATE ZTRANSACTION SET ZREFERENCED_TRANSACTION = $b WHERE Z_PK = $a", ("$a", first), ("$b", second));
        Run("UPDATE ZTRANSACTION SET ZREFERENCED_TRANSACTION = $b WHERE Z_PK = $a", ("$a", second), ("$b", first));
    }

    public string UuidOfTransaction(long pk) => Scalar("SELECT ZRECORDNAME FROM ZTRANSACTION WHERE Z_PK = $p", ("$p", pk));
    public string UuidOfAccount(long pk)     => Scalar("SELECT ZRECORDNAME FROM ZACCOUNT WHERE Z_PK = $p", ("$p", pk));

    private string Scalar(string sql, (string Name, object? Value) parameter)
    {
        using var command = _writer!.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        return (string)command.ExecuteScalar()!;
    }

    /// <summary>Asks the writer to move the whole log into the database file; true when something (an open reader) stops it.</summary>
    public bool CheckpointIsBusy()
    {
        using var command = _writer!.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
        using var reader = command.ExecuteReader();
        reader.Read();
        return reader.GetInt64(0) != 0;
    }

    // ── What the tests compare ──────────────────────────────────────────────────

    /// <summary>The names, sizes, last write times and content hashes of the files of the database (without the "-shm" file, which readers always touch).</summary>
    public string Fingerprint() => string.Join("\n", Directory.GetFiles(Folder).OrderBy(f => f, StringComparer.Ordinal).Select(f =>
    {
        var name = System.IO.Path.GetFileName(f);
        if (name.EndsWith("-shm", StringComparison.Ordinal)) return name;
        var bytes = File.ReadAllBytes(f);
        return $"{name}|{bytes.Length}|{File.GetLastWriteTimeUtc(f).Ticks}|{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))}";
    }));

    public string FileNames() => string.Join(",", Directory.GetFiles(Folder).Select(System.IO.Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
}
