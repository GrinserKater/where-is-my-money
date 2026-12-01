using System.Reflection;

namespace WhereIsMyMoney.Desktop;

/// <summary>Name, version and author line of the application, defined once (the version in the project file).</summary>
public static class AppInfo
{
    public const string Name = "Where is My Money";

    /// <summary>The author line shown in the About window (and in the app bundle).</summary>
    public const string Copyright = "© 2026 Der grinse Kater";

    /// <summary>The version from the project file, without build metadata (e.g. "1.0").</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var assembly      = typeof(AppInfo).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
            return informational.Split('+')[0];

        var version = assembly.GetName().Version;
        return version is null ? "1.0" : $"{version.Major}.{version.Minor}";
    }
}
