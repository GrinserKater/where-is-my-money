using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WhereIsMyMoney.Repository.Tests;

/// <summary>The files that the code needs to be published (#117): the licence, the notices of what it uses, nothing that is not meant for the public.</summary>
public class PublicationFilesTests
{
    private static readonly string Root = FindRoot();

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WhereIsMyMoney.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string RootPath(string relative) => Path.Combine(Root, relative);

    private static string Text(string relative) => File.ReadAllText(RootPath(relative));

    private static IEnumerable<string> Files(string folder, string pattern) =>
        Directory.EnumerateFiles(RootPath(folder), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    // ── the licence ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheLicence_IsMit_AndTheOwnerOfTheRightsIsNamed()
    {
        var licence = Text("LICENSE");

        Assert.Contains("\nMIT License\n", licence);
        Assert.Contains("Copyright (c) 2026 Sergei Ostashev", licence);
        Assert.Contains("Permission is hereby granted, free of charge, to any person obtaining a copy", licence);
        Assert.Contains("THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND", licence);
    }

    [Fact]
    public void TheLicence_StartsWithTheCommonsClause_WhichDoesNotGrantTheRightToSellTheSoftware()
    {
        var licence = Regex.Replace(Text("LICENSE"), @"\s+", " ");

        Assert.StartsWith("\"Commons Clause\" License Condition v1.0 The Software is provided to you by the Licensor under the License, as defined below, subject to the following condition.", licence);
        Assert.Contains("the License does not grant to you, the right to Sell the Software.", licence);
        Assert.Contains("For purposes of the foregoing, \"Sell\" means practicing any or all of the rights granted to you under the License to provide to third parties, for a fee or other consideration (including without limitation fees for hosting or consulting/ support services related to the Software),", licence);
        Assert.Contains("a product or service whose value derives, entirely or substantially, from the functionality of the Software.", licence);
        Assert.Contains("must also include this Commons Clause License Condition notice.", licence);
    }

    [Fact]
    public void TheCommonsClause_NamesTheSoftwareTheLicenceAndTheLicensor_BeforeTheMitText()
    {
        var licence = Text("LICENSE");

        var fields = "Software: Where Is My Money\nLicense: MIT\nLicensor: Sergei Ostashev";
        Assert.Contains(fields, licence);
        Assert.True(licence.IndexOf(fields, StringComparison.Ordinal) < licence.IndexOf("\nMIT License\n", StringComparison.Ordinal));
    }

    [Fact]
    public void TheReadme_HasASectionOfTheLicence_ThatLinksTheFileAndTheNotices()
    {
        var readme = Text("README.md");

        Assert.Contains("## License", readme);
        var section = readme[readme.IndexOf("## License", StringComparison.Ordinal)..];
        Assert.Contains("MIT", section);
        Assert.Contains("Commons Clause", section);
        Assert.Contains("(LICENSE)", section);
        Assert.Contains("(THIRD-PARTY-NOTICES.md)", section);
    }

    [Fact]
    public void TheReadme_SaysThatTheSoftwareMayNotBeSold_AndThatItIsNotOpenSource()
    {
        var readme = Text("README.md");

        var section = readme[readme.IndexOf("## License", StringComparison.Ordinal)..];
        section = section[..section.IndexOf("## Features to come later", StringComparison.Ordinal)];
        Assert.Contains("may not be sold", section);
        Assert.Contains("not open source", section);
    }

    [Fact]
    public void TheReadme_ExplainsTheReferencesOfTheOlderCommits_AndDoesNotDescribeASecondRepository()
    {
        var readme = Text("README.md");

        Assert.DoesNotContain("## Publishing", readme);
        Assert.DoesNotContain("publish-public.sh", readme);
        Assert.Contains("## About the history", readme);
        var section = readme[readme.IndexOf("## About the history", StringComparison.Ordinal)..];
        section = section[..section.IndexOf("\n## ", 1, StringComparison.Ordinal)];
        Assert.Contains("older commits", section);
        Assert.Contains("which is not public", section);
    }

    [Fact]
    public void TheReadme_SaysThatEveryPullRequestIsBuiltAndTested()
    {
        var readme = Text("README.md");

        Assert.Contains("## Checks", readme);
        var section = readme[readme.IndexOf("## Checks", StringComparison.Ordinal)..];
        section = section[..section.IndexOf("\n## ", 1, StringComparison.Ordinal)];
        Assert.Contains("Every pull request into `master` is built and tested", section);
        Assert.Contains(".github/workflows/ci.yml", section);
        Assert.True(File.Exists(RootPath(".github/workflows/ci.yml")));
    }

    // ── the notices of what the application uses ────────────────────────────────────────

    private static IEnumerable<string> PackagesOfTheApplication() =>
        Files("src", "*.csproj")
            .SelectMany(project => XDocument.Load(project).Descendants("PackageReference"))
            .Select(reference => (string)reference.Attribute("Include")!)
            .Distinct();

    [Fact]
    public void TheNotices_NameEveryPackageOfTheApplicationProjects()
    {
        var notices = Text("THIRD-PARTY-NOTICES.md");

        var packages = PackagesOfTheApplication().ToList();

        Assert.NotEmpty(packages);
        Assert.All(packages, package => Assert.Contains(package, notices));
    }

    [Fact]
    public void TheNotices_CarryTheTextsThatTheLicencesOfWhatIsShippedAsk()
    {
        var notices = Text("THIRD-PARTY-NOTICES.md");

        // the MIT text with the copyright lines of the packages, the BSD text of Skia, the licences and the owners of the parts that
        // the graphics and the database bring along, and the font
        Assert.Contains("Permission is hereby granted, free of charge", notices);
        Assert.Contains("Copyright 2013-2026 © The AvaloniaUI Project", notices);
        Assert.Contains("Copyright (c) 2021 Alberto Rodriguez Orozco", notices);
        Assert.Contains("Redistributions in binary form must reproduce the above copyright", notices);
        Assert.Contains("| BSD-3-Clause | Copyright (c) 2011 Google Inc. |", notices);
        Assert.Contains("| \"Old MIT\" | Copyright © 2010-2022 Google, Inc.", notices);
        Assert.Contains("Apache-2.0", notices);
        Assert.Contains("Copyright 2014-2024 SourceGear, LLC", notices);
        Assert.Contains("SQLite", notices);
        Assert.Contains("| public domain |", notices);
        Assert.Contains("Manrope", notices);
        Assert.Contains("SIL Open Font License", notices);
    }

    [Fact]
    public void TheNotices_SayWhichPackagesAreOnlyUsedToBuild()
    {
        var notices = Text("THIRD-PARTY-NOTICES.md");

        Assert.Contains("MinVer", notices);
        Assert.Matches(new Regex(@"build", RegexOptions.IgnoreCase), notices[notices.IndexOf("MinVer", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void TheFont_HasItsLicenceNextToIt()
    {
        var licence = Text("src/WhereIsMyMoney.Desktop/Assets/Fonts/OFL.txt");

        Assert.Contains("The Manrope Project Authors", licence);
        Assert.Contains("SIL OPEN FONT LICENSE Version 1.1", licence);
        Assert.NotEmpty(Directory.GetFiles(RootPath("src/WhereIsMyMoney.Desktop/Assets/Fonts"), "Manrope-*.ttf"));
    }

    // ── the files for the people who use the project and help with it (#2) ─────────────────────────

    [Fact]
    public void TheSecurityPolicy_SaysHowToReportAVulnerabilityPrivately()
    {
        var policy = Text("SECURITY.md");

        Assert.Contains("# Security policy", policy);
        Assert.Contains("[Report a vulnerability](https://github.com/GrinserKater/where-is-my-money/security/advisories/new)", policy);
        Assert.Contains("privately", policy);
        Assert.DoesNotContain("@", policy);
    }

    [Fact]
    public void TheSecurityPolicy_SaysThatOnlyTheLatestReleaseGetsFixes()
    {
        var policy = Text("SECURITY.md");

        Assert.Contains("## Supported versions", policy);
        Assert.Contains("Only the latest release gets fixes", policy);
        Assert.Contains("https://github.com/GrinserKater/where-is-my-money/releases/latest", policy);
    }

    [Fact]
    public void TheGuideForContributors_SaysHowToBuildAndTest()
    {
        var guide = Text("CONTRIBUTING.md");

        Assert.Contains("# Contributing", guide);
        Assert.Contains("## Building and testing", guide);
        Assert.Contains(".NET 10 SDK", guide);
        Assert.Contains("dotnet build WhereIsMyMoney.slnx -c Release -warnaserror -warnnotaserror:NU1901,NU1902,NU1903,NU1904", guide);
        Assert.Contains("dotnet test WhereIsMyMoney.slnx -c Release", guide);
        Assert.Contains("tests/release-scripts/run-tests.sh", guide);
    }

    [Fact]
    public void TheGuideForContributors_SaysHowToProposeAChange_AndWhichPrefixOfTheTitleMakesARelease()
    {
        var guide = Text("CONTRIBUTING.md");

        Assert.Contains("## Proposing a change", guide);
        Assert.Contains("open an issue first", guide);
        Assert.Contains("pull request into `master`", guide);
        Assert.Contains("`feat!:`", guide);
        Assert.Contains("`feat:`", guide);
        Assert.Contains("`fix:`", guide);
        Assert.Contains("`perf:`", guide);
        Assert.Contains("no release", guide);
        Assert.Contains("`## Summary`", guide);
        Assert.Contains("check of GitHub Actions must pass", guide);
        Assert.Contains("only the owner merges", guide);
    }

    [Fact]
    public void TheGuideForContributors_SaysThatAContributionIsUnderTheLicenceOfTheProject()
    {
        var guide = Text("CONTRIBUTING.md");

        Assert.Contains("## Licence of a contribution", guide);
        Assert.Contains("MIT License with the Commons Clause condition", guide);
        Assert.Contains("(LICENSE)", guide);
    }

    [Fact]
    public void TheReadme_LinksTheGuideForContributors()
    {
        var readme = Text("README.md");

        var section = readme[readme.IndexOf("## Contributing", StringComparison.Ordinal)..];
        section = section[..section.IndexOf("\n## ", 1, StringComparison.Ordinal)];
        Assert.Contains("(CONTRIBUTING.md)", section);
    }

    [Fact]
    public void TheReadme_LinksTheSecurityPolicy()
    {
        var readme = Text("README.md");

        Assert.Contains("## Contributing", readme);
        var section = readme[readme.IndexOf("## Contributing", StringComparison.Ordinal)..];
        section = section[..section.IndexOf("\n## ", 1, StringComparison.Ordinal)];
        Assert.Contains("(SECURITY.md)", section);
    }

    // ── the owner of the code ───────────────────────────────────────────────────────────

    [Fact]
    public void TheCodeowners_NameTheOwnerForTheWholeRepository()
    {
        Assert.True(File.Exists(RootPath(".github/CODEOWNERS")));

        var rules = Text(".github/CODEOWNERS")
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'));

        Assert.Contains("* @GrinserKater", rules);
    }

    // ── what is not published ───────────────────────────────────────────────────────────

    [Fact]
    public void TheLogoOfAvalonia_IsNotInTheAssets()
    {
        Assert.False(File.Exists(RootPath("src/WhereIsMyMoney.Desktop/Assets/avalonia-logo.ico")));
        Assert.DoesNotContain(Files("src", "*"), f => Path.GetFileName(f).Contains("avalonia-logo", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ThePackageOfTheDeveloperTools_WhichHasNoLicence_IsNotUsed()
    {
        Assert.DoesNotContain("AvaloniaUI.DiagnosticsSupport", PackagesOfTheApplication());
        Assert.DoesNotContain("DiagnosticsSupport", Text("README.md"));
        Assert.DoesNotContain("WithDeveloperTools", Text("src/WhereIsMyMoney.Desktop/Program.cs"));
    }

    [Fact]
    public void TheRulesOfWorkOfTheOwner_AreNotPartOfTheRepository()
    {
        var lines = Text(".gitignore").Split('\n').Select(l => l.Trim());

        Assert.Contains("CLAUDE.md", lines);
    }

    [Fact]
    public void ThereAreNoEmptyPlaceholderFiles()
    {
        Assert.Empty(Files("src", ".gitkeep"));
        Assert.Empty(Files("tests", ".gitkeep"));
    }

    [Fact]
    public void TheComments_AreInEnglish()
    {
        var polish = new Regex("[ąćęłńóśźżĄĆĘŁŃÓŚŹŻ]");
        var found = Files("src", "*.cs").Concat(Files("tests", "*.cs"))
            .SelectMany(file => File.ReadLines(file).Select((line, i) => (file, line, number: i + 1)))
            .Where(x => x.line.TrimStart().StartsWith("//") && polish.IsMatch(x.line))
            .Select(x => $"{Path.GetRelativePath(Root, x.file)}:{x.number}")
            .ToList();

        Assert.Empty(found);
    }
}
