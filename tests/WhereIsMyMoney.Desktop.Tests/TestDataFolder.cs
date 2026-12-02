using System.Runtime.CompilerServices;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// Points the data folder of the app at a temporary folder for the whole test run (#56), before anything of the app is used:
/// the tests must never read or write the real folders of the user (the database and the UI preferences).
/// </summary>
internal static class TestDataFolder
{
    public static string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "WhereIsMyMoney.Tests", Guid.NewGuid().ToString("N"));

    [ModuleInitializer]
    internal static void Isolate()
    {
        Environment.SetEnvironmentVariable("WHEREISMYMONEY_DATA_DIR", Path);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { if (Directory.Exists(Path)) Directory.Delete(Path, true); }
            catch (IOException) { /* a temporary folder: left for the system to clean */ }
        };
    }
}
