using WhereIsMyMoney.Shared.Results;

namespace WhereIsMyMoney.Persistence.Importers.DebitAndCredit;

/// <summary>Finds the live database of Debit&amp;Credit for macOS (its group container).</summary>
/// <param name="homeFolder">The home folder of the user. The application decides where the folders of the system are (one place for them), so it is given here.</param>
public class DebitAndCreditLocator(string homeFolder)
{
    private const string GroupContainer = "38AJRG7QR9.group.com.mr-brightside.debitandcredit";
    private const string DatabaseFile   = "DebitAndCreditDatabase.sqlite";

    /// <summary>Where the database is (or would be).</summary>
    public string DatabasePath => Path.Combine(homeFolder, "Library", "Group Containers", GroupContainer, DatabaseFile);

    /// <summary>The path of the database, or a <see cref="DebitAndCreditErrorKind.NotFound"/> failure when it is not there.</summary>
    public Result<string> Locate() => File.Exists(DatabasePath)
        ? Result<string>.Success(DatabasePath)
        : Result<string>.Failure(DebitAndCreditReader.NotFound(DatabasePath));
}
