using System.Reflection;

namespace WhereIsMyMoney.Desktop;

/// <summary>Name, version and author line of the application, defined once (Product, Version and Copyright in the project file).</summary>
public static class AppInfo
{
    private static readonly Assembly Assembly = typeof(AppInfo).Assembly;

    /// <summary>The name of the application, e.g. "Where is My Money".</summary>
    public static string Name { get; } =
        Assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? Assembly.GetName().Name!;

    /// <summary>Production only when the build was marked so (a build for a macOS runtime, see the project file); otherwise Development.</summary>
    public static AppEnvironment Environment { get; } = ReadEnvironment(Assembly.GetCustomAttributes<AssemblyMetadataAttribute>());

    /// <summary>The environment from the metadata of the assembly: Production only for the marker "AppEnvironment" = "Production".</summary>
    public static AppEnvironment ReadEnvironment(IEnumerable<AssemblyMetadataAttribute> metadata) =>
        metadata.Any(m => m.Key == "AppEnvironment" && m.Value == "Production") ? AppEnvironment.Production : AppEnvironment.Development;

    /// <summary>The title of the main window: the name, and "(DEV)" after it when the app works on the test data.</summary>
    public static string TitleFor(AppEnvironment environment) =>
        environment == AppEnvironment.Development ? $"{Name} (DEV)" : Name;

    /// <summary>The title of the main window of this run.</summary>
    public static string WindowTitle { get; } = TitleFor(Environment);

    /// <summary>The author line shown in the About window (and in the app bundle).</summary>
    public static string Copyright { get; } =
        Assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;

    /// <summary>The version from the project file, without build metadata (e.g. "1.0").</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        var assembly      = Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
            return informational.Split('+')[0];

        var version = assembly.GetName().Version;
        return version is null ? "1.0" : $"{version.Major}.{version.Minor}";
    }
}
