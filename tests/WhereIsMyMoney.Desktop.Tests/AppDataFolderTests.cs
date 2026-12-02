using System.Reflection;
using System.Xml.Linq;
using WhereIsMyMoney.Desktop.Services;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The test data and the production data are kept apart (#56): the app is Production only when it was built for a macOS runtime,
/// and the database and the UI preferences are in the data folder of its environment.
/// </summary>
public class AppDataFolderTests
{
    private const string Base = "/Users/someone/Library/Application Support";

    // ── The data folder ─────────────────────────────────────────────────────────

    [Fact]
    public void Production_UsesTheFolderWithTheNameOfTheApp()
    {
        Assert.Equal($"{Base}/WhereIsMyMoney", AppDataFolder.Resolve(AppEnvironment.Production, Base, null).Replace('\\', '/'));
    }

    [Fact]
    public void Development_UsesTheFolderOfTheTestData()
    {
        Assert.Equal($"{Base}/WhereIsMyMoney.Dev", AppDataFolder.Resolve(AppEnvironment.Development, Base, null).Replace('\\', '/'));
    }

    [Theory]
    [InlineData(AppEnvironment.Production)]
    [InlineData(AppEnvironment.Development)]
    public void TheOverride_WinsInEitherEnvironment(AppEnvironment environment)
    {
        Assert.Equal("/tmp/copy-of-the-data", AppDataFolder.Resolve(environment, Base, "/tmp/copy-of-the-data"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyOverride_IsIgnored(string? value)
    {
        Assert.Equal(AppDataFolder.Resolve(AppEnvironment.Development, Base, null), AppDataFolder.Resolve(AppEnvironment.Development, Base, value));
    }

    [Fact]
    public void TheOverride_IsTrimmed()
    {
        Assert.Equal("/tmp/copy-of-the-data", AppDataFolder.Resolve(AppEnvironment.Production, Base, "  /tmp/copy-of-the-data \n"));
    }

    [Fact]
    public void TheTwoEnvironments_NeverShareAFolder()
    {
        Assert.NotEqual(AppDataFolder.Resolve(AppEnvironment.Production, Base, null), AppDataFolder.Resolve(AppEnvironment.Development, Base, null));
    }

    [Fact]
    public void TheOverrideVariable_HasTheAgreedName()
    {
        Assert.Equal("WHEREISMYMONEY_DATA_DIR", AppDataFolder.OverrideVariable);
    }

    [Fact]
    public void TheDatabaseAndThePreferences_AreInTheDataFolder()
    {
        Assert.Equal(Path.Combine(AppDataFolder.Current, "data.db"), AppDataFolder.DatabasePath);
        Assert.Equal(Path.Combine(AppDataFolder.Current, "ui-prefs.json"), AppDataFolder.PreferencesPath);
    }

    // ── The environment ─────────────────────────────────────────────────────────

    private static AssemblyMetadataAttribute Meta(string key, string value) => new(key, value);

    [Fact]
    public void WithoutTheMarker_TheAppIsDevelopment()
    {
        Assert.Equal(AppEnvironment.Development, AppInfo.ReadEnvironment([]));
        Assert.Equal(AppEnvironment.Development, AppInfo.ReadEnvironment([Meta("Other", "Production")]));
    }

    [Fact]
    public void TheMarker_MakesTheAppProduction()
    {
        Assert.Equal(AppEnvironment.Production, AppInfo.ReadEnvironment([Meta("AppEnvironment", "Production")]));
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Staging")]
    [InlineData("")]
    public void AnythingElse_IsDevelopment(string value)
    {
        Assert.Equal(AppEnvironment.Development, AppInfo.ReadEnvironment([Meta("AppEnvironment", value)]));
    }

    [Fact]
    public void ARunOfTheTests_IsDevelopment_BecauseItIsNotBuiltForAMacOsRuntime()
    {
        Assert.Equal(AppEnvironment.Development, AppInfo.Environment);
    }

    // ── The marker of the build ─────────────────────────────────────────────────

    private static string DesktopRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "WhereIsMyMoney.Desktop")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src");
    }

    [Fact]
    public void TheProjectFile_MarksOnlyABuildForAMacOsRuntime_AsProduction()
    {
        var project = XDocument.Load(Path.Combine(DesktopRoot(), "WhereIsMyMoney.Desktop", "WhereIsMyMoney.Desktop.csproj"));
        var marker  = project.Descendants("AssemblyMetadata").Single();

        Assert.Equal("AppEnvironment", marker.Attribute("Include")!.Value);
        Assert.Equal("Production", marker.Attribute("Value")!.Value);
        var condition = marker.Parent!.Attribute("Condition")!.Value;
        Assert.Contains("RuntimeIdentifier.StartsWith('osx-')", condition);
    }

    // ── One place for the paths, and no test touches the real folders ───────────

    [Fact]
    public void NothingButTheDataFolder_BuildsAPathInTheApplicationDataFolder()
    {
        var offenders = Directory.EnumerateFiles(DesktopRoot(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                     && Path.GetFileName(f) != "AppDataFolder.cs")
            .Where(f => File.ReadAllText(f).Contains("SpecialFolder."))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void TheDatabaseAndThePreferences_UseTheDataFolder()
    {
        var app   = File.ReadAllText(Path.Combine(DesktopRoot(), "WhereIsMyMoney.Desktop", "App.axaml.cs"));
        var store = File.ReadAllText(Path.Combine(DesktopRoot(), "WhereIsMyMoney.Desktop", "Services", "UiPreferencesStore.cs"));

        Assert.Contains("AppDataFolder.DatabasePath", app);
        Assert.Contains("AppDataFolder.PreferencesPath", store);
    }

    [Fact]
    public void TheTests_UseATemporaryDataFolder_NotTheRealOne()
    {
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhereIsMyMoney");

        Assert.Equal(TestDataFolder.Path, AppDataFolder.Current);
        Assert.StartsWith(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), AppDataFolder.Current);
        Assert.NotEqual(real, AppDataFolder.Current);
        Assert.NotEqual(real + ".Dev", AppDataFolder.Current);
        Assert.DoesNotContain("Application Support", AppDataFolder.PreferencesPath);
    }
}
