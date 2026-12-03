using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The macOS app bundle (#54): the name, the version and the author line are defined once, in the project file; the MSBuild
/// target that builds "Where is My Money.app" and its Info.plist template take them from there. The publish itself (it needs
/// macOS and takes more than a minute) is not run here; the pieces it is made of are checked.
/// </summary>
public class MacBundleTests
{
    private const string Packaging = "Packaging/macOS/";

    private static string DesktopPath(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "WhereIsMyMoney.Desktop")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "WhereIsMyMoney.Desktop", relative);
    }

    private static string Text(string relative) => File.ReadAllText(DesktopPath(relative));

    private static XDocument Project => XDocument.Load(DesktopPath("WhereIsMyMoney.Desktop.csproj"));

    private static string ProjectProperty(string name) =>
        Project.Descendants(name).Single(e => e.Parent?.Attribute("Condition") is null).Value;

    private static readonly string[] Tokens = ["@BundleName@", "@BundleDisplayName@", "@Executable@", "@BundleIdentifier@", "@Version@", "@Copyright@", "@MinimumSystemVersion@"];

    // ── The name, the version and the author line: one place ───────────────────

    [Fact]
    public void TheProjectFile_DefinesTheProductAndTheCopyright()
    {
        Assert.Equal("Where is My Money", ProjectProperty("Product"));
        Assert.Equal("© 2026 Der grinse Kater", ProjectProperty("Copyright"));
    }

    [Fact]
    public void AppInfo_ReadsTheNameAndTheCopyright_FromTheAssembly()
    {
        var assembly = typeof(AppInfo).Assembly;

        Assert.Equal(assembly.GetCustomAttribute<AssemblyProductAttribute>()!.Product, AppInfo.Name);
        Assert.Equal(assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()!.Copyright, AppInfo.Copyright);
        Assert.Equal("Where is My Money", AppInfo.Name);
        Assert.Equal("© 2026 Der grinse Kater", AppInfo.Copyright);
    }

    [Fact]
    public void TheProjectFile_ImportsTheBundleTargets_AndIsSelfContainedOnlyForMacOsRuntimes()
    {
        var project = Text("WhereIsMyMoney.Desktop.csproj");

        Assert.Contains("<Import Project=\"Packaging/macOS/MacApp.targets\"", project);
        var selfContained = Project.Descendants("SelfContained").Single();
        Assert.Contains("RuntimeIdentifier", selfContained.Parent!.Attribute("Condition")!.Value);
        Assert.Contains("osx-", selfContained.Parent!.Attribute("Condition")!.Value);
        Assert.Equal("true", selfContained.Value);
    }

    // ── The Info.plist template ─────────────────────────────────────────────────

    private static Dictionary<string, string> PlistEntries(string xml)
    {
        var dict  = XDocument.Parse(xml, LoadOptions.None).Root!.Element("dict")!;
        var items = dict.Elements().ToList();
        var result = new Dictionary<string, string>();
        for (var i = 0; i < items.Count; i += 2)
            result[items[i].Value] = items[i + 1].Name.LocalName == "true" ? "true" : items[i + 1].Value;
        return result;
    }

    [Fact]
    public void TheTemplate_HasEveryKeyOfTheBundle_WithTokensNotWrittenOutValues()
    {
        var template = Text(Packaging + "Info.plist.in");
        var entries  = PlistEntries(template);

        Assert.Equal("@BundleName@",         entries["CFBundleName"]);
        Assert.Equal("@BundleDisplayName@",  entries["CFBundleDisplayName"]);
        Assert.Equal("@Executable@",         entries["CFBundleExecutable"]);
        Assert.Equal("@BundleIdentifier@",   entries["CFBundleIdentifier"]);
        Assert.Equal("@Version@",            entries["CFBundleVersion"]);
        Assert.Equal("@Version@",            entries["CFBundleShortVersionString"]);
        Assert.Equal("@Copyright@",          entries["NSHumanReadableCopyright"]);
        Assert.Equal("@MinimumSystemVersion@", entries["LSMinimumSystemVersion"]);
        Assert.Equal("AppIcon",              entries["CFBundleIconFile"]);
        Assert.Equal("APPL",                 entries["CFBundlePackageType"]);
        Assert.Equal("true",                 entries["NSHighResolutionCapable"]);
        Assert.Equal("public.app-category.finance", entries["LSApplicationCategoryType"]);
        Assert.DoesNotContain("Where is My Money", template);
        Assert.DoesNotContain("Der grinse Kater", template);
    }

    [Fact]
    public void TheTargets_FillEveryTokenOfTheTemplate_FromTheProjectProperties()
    {
        var template = Text(Packaging + "Info.plist.in");
        var targets  = Text(Packaging + "MacApp.targets");
        var used     = Regex.Matches(template, "@\\w+@").Select(m => m.Value).Distinct().ToList();

        Assert.Equal(Tokens.Order(), used.Order());
        foreach (var token in used)
            Assert.Matches($"Replace\\('{token}',\\s*'[^']*\\$\\(\\w+\\)[^']*'\\)", targets);
    }

    [Fact]
    public void TheInfoPlist_ThatTheTargetsWrite_HasTheNameTheVersionAndTheAuthorLineOfTheProject()
    {
        // evaluates the token → property mapping of the targets file with the values of the project file
        var targets  = Text(Packaging + "MacApp.targets");
        var template = Text(Packaging + "Info.plist.in");
        var values = new Dictionary<string, string>
        {
            ["Product"]   = ProjectProperty("Product"),
            // the numeric version that MinVer computes from the tags (the targets take it from these three properties)
            ["MinVerMajor"] = "1", ["MinVerMinor"] = "2", ["MinVerPatch"] = "3",
            ["Copyright"] = ProjectProperty("Copyright"),
            ["AssemblyName"] = "WhereIsMyMoney.Desktop",   // the default: the name of the project file
        };
        foreach (var property in XDocument.Parse(targets).Descendants("PropertyGroup").Elements().Where(e => !e.Value.Contains("$(") && e.Parent!.Attribute("Condition") is null))
            values[property.Name.LocalName] = property.Value;

        var filled = template;
        foreach (Match m in Regex.Matches(targets, "Replace\\('(@\\w+@)',\\s*'([^']*)'\\)"))
        {
            // the expression of the target, with every $(Property) replaced by its value
            var value = Regex.Replace(m.Groups[2].Value, "\\$\\((\\w+)\\)", e => values.TryGetValue(e.Groups[1].Value, out var v) ? v : $"<unresolved {e.Groups[1].Value}>");
            filled = filled.Replace(m.Groups[1].Value, value);
        }
        var entries = PlistEntries(filled);

        Assert.Equal("Where is My Money", entries["CFBundleName"]);
        Assert.Equal("Where is My Money", entries["CFBundleDisplayName"]);
        Assert.Equal("1.2.3", entries["CFBundleShortVersionString"]);
        Assert.Equal("1.2.3", entries["CFBundleVersion"]);
        Assert.Equal("© 2026 Der grinse Kater", entries["NSHumanReadableCopyright"]);
        Assert.Equal("io.github.grinserkater.whereismymoney", entries["CFBundleIdentifier"]);
        Assert.Equal("WhereIsMyMoney.Desktop", entries["CFBundleExecutable"]);
        Assert.Equal("15.0", entries["LSMinimumSystemVersion"]);
        Assert.DoesNotContain(entries.Values, v => v.Contains("unresolved") || v.Contains('@'));
    }

    // ── The target ──────────────────────────────────────────────────────────────

    [Fact]
    public void TheTarget_RunsOnlyAfterAPublishForAMacOsRuntime_OnMacOs()
    {
        var target = XDocument.Parse(Text(Packaging + "MacApp.targets")).Descendants("Target").Single();

        Assert.Equal("Publish", target.Attribute("AfterTargets")!.Value);
        var condition = target.Attribute("Condition")!.Value;
        Assert.Contains("IsOSPlatform('OSX')", condition);
        Assert.Contains("RuntimeIdentifier.StartsWith('osx-')", condition);
    }

    [Fact]
    public void TheTarget_BuildsTheBundleFromThePublishOutput_WithTheIconAndAnAdHocSignature()
    {
        var targets = Text(Packaging + "MacApp.targets");

        Assert.Contains("$(Product).app", targets);                       // the folder carries the full name
        Assert.Contains("Contents/MacOS", targets);
        Assert.Contains("Contents/Resources", targets);
        Assert.Contains("AppIcon.icns", targets);
        Assert.Contains("Info.plist", targets);
        Assert.Contains("codesign --force --deep -s -", targets);
        Assert.Contains("codesign --verify", targets);
    }

    // ── The icon ────────────────────────────────────────────────────────────────

    [Fact]
    public void TheIcnsFile_IsAValidIconFamily_WithTheSizesFrom16To1024()
    {
        var bytes = File.ReadAllBytes(DesktopPath(Packaging + "AppIcon.icns"));

        Assert.Equal("icns", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(bytes.Length, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(4, 4)));

        var types = new List<string>();
        for (var offset = 8; offset < bytes.Length;)
        {
            types.Add(System.Text.Encoding.ASCII.GetString(bytes, offset, 4));
            offset += System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset + 4, 4));
        }
        // 16, 32, 128, 256, 512 and 1024 px and their @2x forms (what iconutil writes)
        foreach (var type in new[] { "ic04", "ic05", "ic07", "ic08", "ic09", "ic10", "ic11", "ic12", "ic13", "ic14" })
            Assert.Contains(type, types);
    }

    [Fact]
    public void TheIcnsFile_IsNotEmbeddedInTheApplicationAsAnAvaloniaResource()
    {
        // Assets/** is embedded; the bundle icon belongs next to the target, not into the application
        Assert.False(File.Exists(DesktopPath("Assets/AppIcon/AppIcon.icns")));
        Assert.True(File.Exists(DesktopPath(Packaging + "AppIcon.icns")));
    }

    // ── The temporary Dock icon is gone ─────────────────────────────────────────

    [Fact]
    public void TheDockIconWorkaround_IsRemoved()
    {
        Assert.False(File.Exists(DesktopPath("Platform/MacDockIcon.cs")));
        Assert.DoesNotContain("MacDockIcon", Text("App.axaml.cs"));
        Assert.DoesNotContain("libobjc", string.Join("\n", Directory.EnumerateFiles(DesktopPath(""), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Select(File.ReadAllText)));
    }
}
