using Microsoft.Data.Sqlite;
using WhereIsMyMoney.Persistence.Importers.DebitAndCredit;
using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Tests;

/// <summary>Finding the database of Debit&amp;Credit.</summary>
public class DebitAndCreditLocatorTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("wimm-home-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    [Fact]
    public void TheDatabase_IsInTheGroupContainerOfTheApplication()
    {
        var locator = new DebitAndCreditLocator(_home);

        Assert.Equal(
            Path.Combine(_home, "Library", "Group Containers", "38AJRG7QR9.group.com.mr-brightside.debitandcredit", "DebitAndCreditDatabase.sqlite"),
            locator.DatabasePath);
    }

    [Fact]
    public void Locate_ReportsNotFound_WhenThereIsNoDatabase()
    {
        var result = new DebitAndCreditLocator(_home).Locate();

        Assert.False(result.IsSuccess);
        var error = Assert.IsType<DebitAndCreditException>(result.Error);
        Assert.Equal(DebitAndCreditErrorKind.NotFound, error.Kind);
        Assert.Contains("not found", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Locate_ReturnsThePath_WhenTheDatabaseExists()
    {
        var locator = new DebitAndCreditLocator(_home);
        Directory.CreateDirectory(Path.GetDirectoryName(locator.DatabasePath)!);
        File.WriteAllText(locator.DatabasePath, "x");

        var result = locator.Locate();

        Assert.True(result.IsSuccess);
        Assert.Equal(locator.DatabasePath, result.Value);
    }
}

/// <summary>Reading the database of Debit&amp;Credit: the schema check, the mapping of the data, and the promise never to change the original.</summary>
public class DebitAndCreditReaderTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 3, 14, 12, 30, 15, TimeSpan.Zero);

    private readonly DebitAndCreditTestDatabase _db = new();
    private readonly DebitAndCreditReader       _reader = new();

    public void Dispose() => _db.Dispose();

    private DebitAndCreditData Read()
    {
        var result = _reader.Read(_db.Path);
        Assert.True(result.IsSuccess, result.Error?.Message);
        return result.Value!;
    }

    private static DebitAndCreditException Failure(Result<DebitAndCreditData> result)
    {
        Assert.False(result.IsSuccess);
        return Assert.IsType<DebitAndCreditException>(result.Error);
    }

    // ── The schema ──────────────────────────────────────────────────────────────

    [Fact]
    public void AnEmptyDatabase_OfTheKnownSchema_ReadsAsNothing()
    {
        var data = Read();

        Assert.Empty(data.Accounts);
        Assert.Empty(data.Transactions);
        Assert.Empty(data.SkippedRows);
        Assert.Null(data.FirstDate);
        Assert.Null(data.LastDate);
    }

    [Fact]
    public void ATableThatIsMissing_IsAnUnknownSchema_AndNamesTheTable()
    {
        using var db = new DebitAndCreditTestDatabase(
            string.Join("\n", DebitAndCreditTestDatabase.Schema.Split('\n').Where(l => !l.Contains("TABLE ZTRANSACTION_TAG ("))));

        var error = Failure(_reader.Read(db.Path));

        Assert.Equal(DebitAndCreditErrorKind.UnknownSchema, error.Kind);
        Assert.Contains("the table ZTRANSACTION_TAG is missing", error.Message);
    }

    [Fact]
    public void AColumnThatIsMissing_IsAnUnknownSchema_AndNamesTheTableAndTheColumn()
    {
        using var db = new DebitAndCreditTestDatabase(
            DebitAndCreditTestDatabase.Schema.Replace("ZRECORDNAME VARCHAR, ZUPCOMING INTEGER", "ZUPCOMING INTEGER"));

        var error = Failure(_reader.Read(db.Path));

        Assert.Equal(DebitAndCreditErrorKind.UnknownSchema, error.Kind);
        Assert.Contains("ZTRANSACTION", error.Message);
        Assert.Contains("ZRECORDNAME", error.Message);
    }

    [Fact]
    public void AFileThatIsNotADatabase_IsDamaged()
    {
        var path = Path.Combine(_db.Folder, "text.sqlite");
        File.WriteAllText(path, new string('x', 500));

        var error = Failure(_reader.Read(path));

        Assert.Equal(DebitAndCreditErrorKind.Damaged, error.Kind);
    }

    [Fact]
    public void ADatabaseWhoseContentIsCorrupt_IsDamaged()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -1L);
        _db.CloseWriter();
        var bytes = File.ReadAllBytes(_db.Path);
        Array.Fill(bytes, (byte)0xFF, 4096, bytes.Length - 4096);   // the first page (the schema) stays, the tables are garbage
        File.WriteAllBytes(_db.Path, bytes);

        var error = Failure(_reader.Read(_db.Path));

        Assert.Equal(DebitAndCreditErrorKind.Damaged, error.Kind);
    }

    [Fact]
    public void AnEmptyFile_IsAnUnknownSchema()
    {
        var path = Path.Combine(_db.Folder, "empty.sqlite");
        File.WriteAllBytes(path, []);

        var error = Failure(_reader.Read(path));

        Assert.Equal(DebitAndCreditErrorKind.UnknownSchema, error.Kind);
    }

    [Fact]
    public void AFileThatDoesNotExist_IsNotFound_AndIsNotCreated()
    {
        var path = Path.Combine(_db.Folder, "missing.sqlite");

        var error = Failure(_reader.Read(path));

        Assert.Equal(DebitAndCreditErrorKind.NotFound, error.Kind);
        Assert.False(File.Exists(path));
    }

    // ── The accounts ────────────────────────────────────────────────────────────

    [Fact]
    public void Accounts_HaveTheIdTheNameTheCurrencyAndTheHiddenFlag()
    {
        _db.AddAccount("Main", "CHF", uuid: "acc-1");
        _db.AddAccount("Old", "EUR", hidden: true, uuid: "acc-2");

        var data = Read();

        Assert.Equal(
            [new DebitAndCreditAccount("acc-1", "Main", "CHF", false), new DebitAndCreditAccount("acc-2", "Old", "EUR", true)],
            data.Accounts);
    }

    [Fact]
    public void AnAccountDeletedLocally_IsNotReturned_AndNeitherAreItsTransactions()
    {
        var gone = _db.AddAccount("Gone", deletedLocally: true);
        _db.AddAccount("Kept");
        _db.AddTransaction(gone, 0, -1L);

        var data = Read();

        Assert.Equal(["Kept"], data.Accounts.Select(a => a.Name));
        Assert.Empty(data.Transactions);
        Assert.Empty(data.SkippedRows);
    }

    // ── The transactions ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, DebitAndCreditTransactionType.Expense)]
    [InlineData(1, DebitAndCreditTransactionType.Income)]
    [InlineData(2, DebitAndCreditTransactionType.Transfer)]
    [InlineData(9, DebitAndCreditTransactionType.Unknown)]
    public void TheType_FollowsTheTypeOfTheRow(int raw, DebitAndCreditTransactionType expected)
    {
        var account = _db.AddAccount("Main", uuid: "acc-1");
        _db.AddTransaction(account, raw, 5L, uuid: "tx-1");

        var transaction = Assert.Single(Read().Transactions);

        Assert.Equal(expected, transaction.Type);
        Assert.Equal("tx-1", transaction.Id);
        Assert.Equal("acc-1", transaction.AccountId);
    }

    [Fact]
    public void TheAmount_KeepsItsSign_WhetherItIsStoredAsAnIntegerOrAsAReal()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -12L,  uuid: "int-negative");
        _db.AddTransaction(account, 1, 7L,    uuid: "int-positive");
        _db.AddTransaction(account, 0, -12.5, uuid: "real-negative");
        _db.AddTransaction(account, 1, 1234.56, uuid: "real-positive");

        var amounts = Read().Transactions.ToDictionary(t => t.Id, t => t.Amount);

        Assert.Equal(-12m,     amounts["int-negative"]);
        Assert.Equal(7m,       amounts["int-positive"]);
        Assert.Equal(-12.5m,   amounts["real-negative"]);
        Assert.Equal(1234.56m, amounts["real-positive"]);
    }

    [Fact]
    public void TheAmount_IsRoundedToTwoDecimalPlaces_OnTheNoiseOfTheFloatingPoint()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 1, 0.1 + 0.2,    uuid: "noise-up");     // 0.30000000000000004
        _db.AddTransaction(account, 0, -(0.1 + 0.7), uuid: "noise-down");   // -0.7999999999999999
        _db.AddTransaction(account, 1, 12.345,       uuid: "half");

        var amounts = Read().Transactions.ToDictionary(t => t.Id, t => t.Amount);

        Assert.Equal(0.30m, amounts["noise-up"]);
        Assert.Equal(-0.80m, amounts["noise-down"]);
        Assert.Equal(12.35m, amounts["half"]);
    }

    [Fact]
    public void TheDate_IsTheSecondsSince2001_InUtc()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 1, 1L, date: 0,                                              uuid: "epoch");
        _db.AddTransaction(account, 1, 1L, date: DebitAndCreditTestDatabase.Seconds(Noon),       uuid: "noon");
        _db.AddTransaction(account, 1, 1L, date: DebitAndCreditTestDatabase.Seconds(Noon) + 0.5, uuid: "half");

        var dates = Read().Transactions.ToDictionary(t => t.Id, t => t.Date);

        Assert.Equal(DebitAndCreditTestDatabase.Epoch, dates["epoch"]);
        Assert.Equal(Noon, dates["noon"]);
        Assert.Equal(Noon.AddSeconds(0.5), dates["half"]);
        Assert.All(dates.Values, d => Assert.Equal(TimeSpan.Zero, d.Offset));
    }

    [Fact]
    public void TheCategory_IsThePathFromTheRootToTheLeaf()
    {
        var account = _db.AddAccount("Main");
        var food = _db.AddCategory("Food");
        var cars = _db.AddCategory("Cars");
        var fuel = _db.AddCategory("Fuel", cars);
        var super = _db.AddCategory("Super Plus", fuel);
        _db.AddTransaction(account, 0, -1L, category: food,  uuid: "one");
        _db.AddTransaction(account, 0, -1L, category: fuel,  uuid: "two");
        _db.AddTransaction(account, 0, -1L, category: super, uuid: "three");
        _db.AddTransaction(account, 0, -1L, category: null,  uuid: "none");

        var paths = Read().Transactions.ToDictionary(t => t.Id, t => t.CategoryPath);

        Assert.Equal(["Food"], paths["one"]);
        Assert.Equal(["Cars", "Fuel"], paths["two"]);
        Assert.Equal(["Cars", "Fuel", "Super Plus"], paths["three"]);
        Assert.Empty(paths["none"]);
    }

    [Fact]
    public void ACategoryThatIsItsOwnAncestor_DoesNotHangTheReading()
    {
        var account = _db.AddAccount("Main");
        var a = _db.AddCategory("A");
        var b = _db.AddCategory("B", a);
        _db.Run("UPDATE ZTRANSACTION_CATEGORY SET ZPARENT = $b WHERE Z_PK = $a", ("$a", a), ("$b", b));
        _db.AddTransaction(account, 0, -1L, category: a);

        var path = Assert.Single(Read().Transactions).CategoryPath;

        Assert.Equal(path.Distinct().Count(), path.Count);
        Assert.Contains("A", path);
    }

    [Fact]
    public void ThePayeeTheDescriptionTheNoteAndTheTag_AreReadByName_AndAreNullWhenThereIsNone()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -1L, payee: _db.AddPayee("Shop"), description: _db.AddDescription("Milk"),
            tag: _db.AddTag("home"), notes: "two bottles", uuid: "full");
        _db.AddTransaction(account, 0, -1L, uuid: "bare");

        var transactions = Read().Transactions.ToDictionary(t => t.Id);

        Assert.Equal("Shop", transactions["full"].Payee);
        Assert.Equal("Milk", transactions["full"].Description);
        Assert.Equal("home", transactions["full"].Tag);
        Assert.Equal("two bottles", transactions["full"].Notes);
        Assert.Null(transactions["bare"].Payee);
        Assert.Null(transactions["bare"].Description);
        Assert.Null(transactions["bare"].Tag);
        Assert.Null(transactions["bare"].Notes);
    }

    [Fact]
    public void ATransfer_IsLinkedToItsOtherLegByTheIdOfTheLeg()
    {
        var chf = _db.AddAccount("Chf", "CHF");
        var eur = _db.AddAccount("Eur", "EUR");
        var out_ = _db.AddTransaction(chf, 2, -100L, uuid: "leg-out");
        var in_  = _db.AddTransaction(eur, 2, 95.5,  uuid: "leg-in");
        _db.Link(out_, in_);

        var transactions = Read().Transactions.ToDictionary(t => t.Id);

        Assert.Equal("leg-in",  transactions["leg-out"].LinkedTransactionId);
        Assert.Equal("leg-out", transactions["leg-in"].LinkedTransactionId);
    }

    [Fact]
    public void ATransactionThatIsNotATransfer_HasNoLink()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -1L);

        Assert.Null(Assert.Single(Read().Transactions).LinkedTransactionId);
    }

    [Fact]
    public void AnUpcomingTransaction_IsReturnedWithTheFlag()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -1L, upcoming: true,  uuid: "later");
        _db.AddTransaction(account, 0, -1L, upcoming: false, uuid: "now");

        var flags = Read().Transactions.ToDictionary(t => t.Id, t => t.IsUpcoming);

        Assert.True(flags["later"]);
        Assert.False(flags["now"]);
    }

    [Fact]
    public void ATransactionMarkedForDeletion_IsNotReturned_AndIsNotReportedEither()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -1L, deleteAfter: 700_000_000, uuid: "doomed");
        _db.AddTransaction(account, 0, -1L, uuid: "kept");

        var data = Read();

        Assert.Equal(["kept"], data.Transactions.Select(t => t.Id));
        Assert.Empty(data.SkippedRows);
    }

    [Fact]
    public void ARowThatCannotBeUsed_IsSkippedAndReported_AndTheOthersAreRead()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -1L, uuid: null);
        _db.AddTransaction(account, 0, -1L, date: null);
        _db.AddTransaction(account, 0, null);
        _db.AddTransaction(account: 9999, 0, -1L);
        _db.AddTransaction(account, 0, -1L, uuid: "good");

        var data = Read();

        Assert.Equal(["good"], data.Transactions.Select(t => t.Id));
        Assert.Equal(4, data.SkippedRows.Count);
        Assert.Contains(data.SkippedRows, r => r.Contains("no id"));
        Assert.Contains(data.SkippedRows, r => r.Contains("no date"));
        Assert.Contains(data.SkippedRows, r => r.Contains("no amount"));
        Assert.Contains(data.SkippedRows, r => r.Contains("unknown account"));
        Assert.All(data.SkippedRows, r => Assert.StartsWith("Transaction #", r));
    }

    [Theory]
    [InlineData("abc",  "unreadable amount")]
    [InlineData(1e300,  "unreadable amount")]
    public void AnAmountThatIsNotANumberOfTheMoney_IsSkippedAndReported(object amount, string reason)
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, amount);

        var data = Read();

        Assert.Empty(data.Transactions);
        Assert.Equal([$"Transaction #1: {reason}"], data.SkippedRows);
    }

    [Theory]
    [InlineData("yesterday")]
    [InlineData(1e18)]
    [InlineData(-1e18)]
    public void ADateThatIsNotADate_IsSkippedAndReported(object date)
    {
        var account = _db.AddAccount("Main");
        _db.Run("INSERT INTO ZTRANSACTION (ZTYPE, ZACCOUNT, ZDATE, ZAMOUNT, ZRECORDNAME) VALUES (0, $a, $d, 1, 'x')", ("$a", account), ("$d", date));

        var data = Read();

        Assert.Empty(data.Transactions);
        Assert.Equal(["Transaction #1: unreadable date"], data.SkippedRows);
    }

    [Fact]
    public void AnAccountWithoutAnIdANameOrACurrency_IsSkippedAndReported_AndTheOthersAreRead()
    {
        _db.Run("INSERT INTO ZACCOUNT (ZNAME, ZRECORDNAME) VALUES ('No currency', 'a-1')");
        _db.Run("INSERT INTO ZACCOUNT (ZNAME, ZCURRENCY) VALUES ('No id', 1)");
        _db.Run("INSERT INTO ZCURRENCY (ZCODE) VALUES ('EUR')");
        _db.Run("INSERT INTO ZACCOUNT (ZCURRENCY, ZRECORDNAME) VALUES (1, 'a-3')");
        _db.AddAccount("Good", uuid: "good");

        var data = Read();

        Assert.Equal(["good"], data.Accounts.Select(a => a.Id));
        Assert.Equal(["Account #1: no currency", "Account #2: no id", "Account #3: no name"], data.SkippedRows);
    }

    [Fact]
    public void TheRange_IsFromTheEarliestToTheLatestTransaction()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -1L, date: DebitAndCreditTestDatabase.Seconds(Noon));
        _db.AddTransaction(account, 0, -1L, date: DebitAndCreditTestDatabase.Seconds(Noon.AddDays(40)));
        _db.AddTransaction(account, 0, -1L, date: DebitAndCreditTestDatabase.Seconds(Noon.AddDays(-3)));

        var data = Read();

        Assert.Equal(Noon.AddDays(-3), data.FirstDate);
        Assert.Equal(Noon.AddDays(40), data.LastDate);
    }

    // ── The original is never changed ───────────────────────────────────────────

    [Fact]
    public void WhileTheWriterIsOpen_NothingOfTheDatabaseOrOfItsLogChanges_AndTheLogIsRead()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -3L, uuid: "in-the-log");
        Assert.True(new FileInfo(_db.Path + "-wal").Length > 0, "the data should be in the log, not in the database file yet");
        var before = _db.Fingerprint();
        var names  = _db.FileNames();

        var data = Read();

        Assert.Equal(["in-the-log"], data.Transactions.Select(t => t.Id));
        Assert.Equal(before, _db.Fingerprint());
        Assert.Equal(names, _db.FileNames());
    }

    [Fact]
    public void WhenNobodyHasItOpen_NothingChanges_NotEvenTheFilesOfTheFolder()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -3L, uuid: "tx");
        _db.CloseWriter();
        var before = _db.Fingerprint();
        var names  = _db.FileNames();

        var data = Read();

        Assert.Equal(["tx"], data.Transactions.Select(t => t.Id));
        Assert.Equal(names, _db.FileNames());
        Assert.Equal(before, _db.Fingerprint());
    }

    // ── Nobody has the database open: it is read as it lies, without a single file being created ──

    private static DebitAndCreditReader ReaderWithHook(Action hook, string step = "immutable-read-done") =>
        new(name => { if (name == step) hook(); });

    [Fact]
    public void WhenNobodyHasItOpen_TheReadingIsDoneOnTheDatabaseAsItLies()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -3L, uuid: "tx");
        _db.CloseWriter();
        var immutableReadings = 0;

        var result = ReaderWithHook(() => immutableReadings++).Read(_db.Path);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, immutableReadings);
    }

    [Fact]
    public void WhenTheLogExists_TheReadingIsNotDoneOnTheDatabaseAsItLies_BecauseTheLogHoldsData()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -3L, uuid: "only-in-the-log");
        var immutableReadings = 0;

        var result = ReaderWithHook(() => immutableReadings++).Read(_db.Path);

        Assert.Equal(["only-in-the-log"], result.Value!.Transactions.Select(t => t.Id));
        Assert.Equal(0, immutableReadings);
    }

    [Theory]
    [InlineData("-wal")]
    [InlineData("-shm")]
    public void WhenAHelperFileExists_SomebodyMayHaveTheDatabaseOpen_SoItIsReadTheUsualWay(string suffix)
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -3L, uuid: "tx");
        _db.CloseWriter();
        File.WriteAllBytes(_db.Path + suffix, []);
        var immutableReadings = 0;

        var result = ReaderWithHook(() => immutableReadings++).Read(_db.Path);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(["tx"], result.Value!.Transactions.Select(t => t.Id));
        Assert.Equal(0, immutableReadings);
    }

    [Fact]
    public void WhenDebitAndCreditIsStartedDuringTheReading_TheDatabaseIsReadAgain_AndTheNewDataIsSeen()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -1L, uuid: "old");
        _db.CloseWriter();
        var reader = ReaderWithHook(() =>
        {
            _db.ReopenWriter();
            _db.AddTransaction(account, 0, -2L, uuid: "new");
        });

        var result = reader.Read(_db.Path);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(["old", "new"], result.Value!.Transactions.Select(t => t.Id));
    }

    [Fact]
    public void WhenTheDatabaseFileIsWrittenDuringTheReading_ItIsReadAgain_TheUsualWay()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -1L, uuid: "tx");
        _db.CloseWriter();
        var reader = ReaderWithHook(() => File.SetLastWriteTimeUtc(_db.Path, DateTime.UtcNow.AddHours(1)));

        var result = reader.Read(_db.Path);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(["tx"], result.Value!.Transactions.Select(t => t.Id));
        Assert.Contains("DebitAndCreditDatabase.sqlite-shm", _db.FileNames());   // the usual reading creates it; the first one never does
    }

    [Fact]
    public void WhenTheSizeOfTheDatabaseFileChangesDuringTheReading_ItIsReadAgain_TheUsualWay()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -1L, uuid: "tx");
        _db.CloseWriter();
        var written = File.GetLastWriteTimeUtc(_db.Path);
        var reader = ReaderWithHook(() =>
        {
            using (var file = new FileStream(_db.Path, FileMode.Append)) file.Write(new byte[4096]);
            File.SetLastWriteTimeUtc(_db.Path, written);   // only the size differs
        });

        var result = reader.Read(_db.Path);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Contains("DebitAndCreditDatabase.sqlite-shm", _db.FileNames());
    }

    [Fact]
    public void ThePathOfTheDatabase_MayHaveSpacesAndCharactersOfAnAddress()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -1L, uuid: "tx");
        _db.CloseWriter();
        var folder = Path.Combine(_db.Folder, "with space #1 ?x %41");
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, "db file.sqlite");
        File.Copy(_db.Path, copy);
        var immutableReadings = 0;

        var result = ReaderWithHook(() => immutableReadings++).Read(copy);

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(["tx"], result.Value!.Transactions.Select(t => t.Id));
        Assert.Equal(1, immutableReadings);
        Assert.Equal(["db file.sqlite"], Directory.GetFiles(folder).Select(Path.GetFileName));
    }

    [Fact]
    public void TheImmutableConnection_RefusesAnyWrite_AndCreatesNothing()
    {
        _db.AddAccount("Main");
        _db.CloseWriter();
        var names = _db.FileNames();
        using (var connection = DebitAndCreditReader.OpenReadOnly(_db.Path, immutable: true))
        {
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE ZINTRUDER (X INTEGER)";

            var error = Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
            Assert.Contains("readonly", error.Message, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(names, _db.FileNames());
    }

    [Fact]
    public void WhenDebitAndCreditWritesDuringTheReading_WhatIsReadIsOneConsistentState()
    {
        var main = _db.AddAccount("Main");
        _db.AddTransaction(main, 0, -1L, uuid: "before");
        var wrote = false;
        var reader = ReaderWithHook(() =>
        {
            var added = _db.AddAccount("Added meanwhile");
            _db.AddTransaction(added, 0, -2L, uuid: "of-the-added-account");
            wrote = true;
        }, step: "accounts-read");

        var data = reader.Read(_db.Path).Value!;

        Assert.True(wrote, "the writing between the two queries did not happen");
        Assert.Equal(["Main"], data.Accounts.Select(a => a.Name));
        Assert.Equal(["before"], data.Transactions.Select(t => t.Id));
        Assert.Empty(data.SkippedRows);   // not a transaction of an account that this reading has not seen
    }

    [Fact]
    public void AfterTheReading_TheWriterCanStillWriteAndCheckpoint()
    {
        var account = _db.AddAccount("Main");
        _db.AddTransaction(account, 0, -3L);
        Read();

        _db.AddTransaction(account, 0, -4L, uuid: "later");

        Assert.False(_db.CheckpointIsBusy());
    }

    [Fact]
    public void TheReader_LeavesNoConnectionOpen_SoTheOwnerOfTheDatabaseStillCleansUpWhenItCloses()
    {
        _db.AddTransaction(_db.AddAccount("Main"), 0, -3L);
        Read();

        _db.CloseWriter();   // the last connection removes the log; it cannot while another one is open

        Assert.Equal("DebitAndCreditDatabase.sqlite", _db.FileNames());
    }

    [Fact]
    public void TheConnection_RefusesAnyWrite()
    {
        _db.AddAccount("Main");
        using var connection = DebitAndCreditReader.OpenReadOnly(_db.Path);

        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE ZINTRUDER (X INTEGER)";

        var error = Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
        Assert.Contains("readonly", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheConnection_DoesNotCreateTheDatabase_WhenItIsMissing()
    {
        var path = Path.Combine(_db.Folder, "nothing.sqlite");

        Assert.ThrowsAny<SqliteException>(() => DebitAndCreditReader.OpenReadOnly(path));
        Assert.False(File.Exists(path));
    }
}
