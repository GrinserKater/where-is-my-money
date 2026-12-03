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

    /// <summary>
    /// The version of this build, without build metadata: the version of the tag on a release ("1.1.0"), a pre-release of the next
    /// patch after it on any other build ("1.1.1-dev.0.5"). MinVer computes it from the git tags (see the project file).
    /// </summary>
    public static string Version { get; } = ResolveVersion(
        Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        Assembly.GetName().Version);

    /// <summary>The informational version without build metadata, or the three numbers of the assembly version when there is none.</summary>
    public static string ResolveVersion(string? informationalVersion, Version? assemblyVersion)
    {
        if (!string.IsNullOrWhiteSpace(informationalVersion))
            return informationalVersion.Split('+')[0];

        return assemblyVersion is null ? "0.0.0" : $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{Math.Max(assemblyVersion.Build, 0)}";
    }
}
