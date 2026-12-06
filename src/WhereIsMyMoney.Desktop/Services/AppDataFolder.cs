namespace WhereIsMyMoney.Desktop.Services;

/// <summary>
/// The folder of the data of the app (#56): the database and the UI preferences. The production app and the test runs have
/// folders of their own, so the work on the app cannot damage the production data. This is the only place where the paths are built.
/// </summary>
public static class AppDataFolder
{
    /// <summary>The variable that makes the app use the given folder instead, in either environment.</summary>
    public const string OverrideVariable = "WHEREISMYMONEY_DATA_DIR";

    private const string ProductionName  = "WhereIsMyMoney";
    private const string DevelopmentName = "WhereIsMyMoney.Dev";

    /// <summary>The folder: the override when it is given, otherwise the folder of the environment in <paramref name="baseFolder"/>.</summary>
    public static string Resolve(AppEnvironment environment, string baseFolder, string? overrideFolder) =>
        string.IsNullOrWhiteSpace(overrideFolder)
            ? Path.Combine(baseFolder, environment == AppEnvironment.Production ? ProductionName : DevelopmentName)
            : overrideFolder.Trim();

    /// <summary>The data folder of this run.</summary>
    public static string Current { get; } = Resolve(
        AppInfo.Environment,
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetEnvironmentVariable(OverrideVariable));

    /// <summary>The home folder of the user: where the data of other applications (Debit&amp;Credit) is looked for.</summary>
    public static string UserHomeFolder { get; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Where the logs of the imports are written.</summary>
    public static string ImportLogsFolder => Path.Combine(Current, "import-logs");

    public static string DatabasePath    => Path.Combine(Current, "data.db");
    public static string PreferencesPath => Path.Combine(Current, "ui-prefs.json");
}
