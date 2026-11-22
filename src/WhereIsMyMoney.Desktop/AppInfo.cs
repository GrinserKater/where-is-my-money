using System.Reflection;

namespace WhereIsMyMoney.Desktop;

/// <summary>Name and version of the application, defined once (the version in the project file).</summary>
public static class AppInfo
{
    public const string Name = "Where is My Money";

    /// <summary>The version from the project file, without build metadata (e.g. "0.1").</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var assembly      = typeof(AppInfo).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
            return informational.Split('+')[0];

        var version = assembly.GetName().Version;
        return version is null ? "0.1" : $"{version.Major}.{version.Minor}";
    }
}
