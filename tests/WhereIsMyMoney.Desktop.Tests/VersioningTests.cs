using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The version of the app comes from the git tags (#33): MinVer, a package of the build, computes it from the latest tag
/// "vX.Y.Z"; it is not written in the project file. The tests check the format and the wiring, not a number, so they pass in a
/// clone without tags too (the version is then 0.0.0-dev.0.N).
/// </summary>
public class VersioningTests
{
    private static readonly Regex SemVer = new(
        @"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$", RegexOptions.Compiled);

    private static string DesktopPath(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "WhereIsMyMoney.Desktop")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "WhereIsMyMoney.Desktop", relative);
    }

    private static XDocument Project => XDocument.Load(DesktopPath("WhereIsMyMoney.Desktop.csproj"));

    private static string TargetsText => File.ReadAllText(DesktopPath("Packaging/macOS/MacApp.targets"));

    // ── The project file ────────────────────────────────────────────────────────

    [Fact]
    public void TheProjectFile_HasNoVersion()
    {
        Assert.DoesNotContain(Project.Descendants("Version"), e => e.Parent?.Name.LocalName == "PropertyGroup");
    }

    [Fact]
    public void TheProjectFile_ReferencesMinVer_AsAPackageOfTheBuildOnly()
    {
        var reference = Project.Descendants("PackageReference").Single(e => e.Attribute("Include")?.Value == "MinVer");

        Assert.Equal("8.0.0", reference.Attribute("Version")!.Value);
        Assert.Equal("all", reference.Attribute("PrivateAssets")!.Value, ignoreCase: true);
    }

    [Fact]
    public void MinVer_ReadsTheTagsWithThePrefixV_AndNamesTheBuildsAfterATagDev()
    {
        Assert.Equal("v", Project.Descendants("MinVerTagPrefix").Single().Value);
        Assert.Equal("dev.0", Project.Descendants("MinVerDefaultPreReleaseIdentifiers").Single().Value);
    }

    // ── The version in the app ──────────────────────────────────────────────────

    [Fact]
    public void TheVersion_OfThisBuild_IsAValidSemVer()
    {
        Assert.Matches(SemVer, AppInfo.Version);
    }

    [Fact]
    public void TheVersion_IsTheInformationalVersionOfTheAssembly_WithoutTheBuildMetadata()
    {
        var informational = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

        Assert.Equal(informational.Split('+')[0], AppInfo.Version);
    }

    [Theory]
    [InlineData("1.2.3", null, "1.2.3")]
    [InlineData("1.2.3-dev.0.5", null, "1.2.3-dev.0.5")]
    [InlineData("1.2.3-dev.0.5+abc1234", null, "1.2.3-dev.0.5")]      // the build metadata is cut
    [InlineData("  ", "2.3.4.0", "2.3.4")]                            // no informational version: the three numbers of the assembly
    [InlineData(null, "2.3.4.0", "2.3.4")]
    [InlineData(null, "2.3", "2.3.0")]                                // an assembly version without the third number
    [InlineData(null, null, "0.0.0")]
    public void ResolveVersion_PrefersTheInformationalVersion_AndFallsBackToThreeNumbers(string? informational, string? assembly, string expected)
    {
        Assert.Equal(expected, AppInfo.ResolveVersion(informational, assembly is null ? null : Version.Parse(assembly)));
    }

    // ── The app bundle ──────────────────────────────────────────────────────────

    [Fact]
    public void TheBundle_TakesTheNumericPartOfTheVersion_FromMinVer()
    {
        // Apple accepts numbers only: a pre-release suffix must not get into CFBundleShortVersionString and CFBundleVersion
        Assert.Contains("Replace('@Version@', '$(MinVerMajor).$(MinVerMinor).$(MinVerPatch)')", TargetsText);
        Assert.DoesNotContain("Replace('@Version@', '$(Version)')", TargetsText);
    }

    [Fact]
    public void TheTarget_Stops_WhenMinVerDidNotComputeTheVersion()
    {
        var target = XDocument.Parse(TargetsText).Descendants("Target").Single();
        var error  = target.Elements("Error").Single();

        Assert.Contains("MinVerMajor", error.Attribute("Condition")!.Value);
        Assert.Contains("MinVerMinor", error.Attribute("Condition")!.Value);
        Assert.Contains("MinVerPatch", error.Attribute("Condition")!.Value);
        // any one of the three missing is enough to stop
        Assert.Equal(2, Regex.Matches(error.Attribute("Condition")!.Value, " or ").Count);
        Assert.DoesNotContain(" and ", error.Attribute("Condition")!.Value);
        Assert.False(string.IsNullOrWhiteSpace(error.Attribute("Text")!.Value));
        // the error comes before anything is written
        Assert.Same(error, target.Elements().First(e => e.Name.LocalName != "PropertyGroup"));
    }
}
