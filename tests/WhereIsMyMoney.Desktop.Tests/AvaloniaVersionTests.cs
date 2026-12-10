using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The version of Avalonia (#74). Up to 12.2.0 the text input method of the system is detached from a text box after a list of
/// suggestions closes (the combo box hands the focus back to the text box from inside a focus handler, which starts a second focus
/// change before the first has ended): a character made with a dead key (Option+u, then u) is then not composed ("¨u" instead of
/// "ü") in the fields with a list (payee, category, tags) until the system resets the input. It is fixed in 12.2.1
/// (AvaloniaUI/Avalonia#23014). The test environment has no text input method of the system, so the bug itself cannot be tested:
/// this test only keeps an older version from coming back by accident.
/// </summary>
public class AvaloniaVersionTests
{
    /// <summary>The oldest version of Avalonia in which the text input method stays attached after a list of suggestions closes.</summary>
    private static readonly Version Minimum = new(12, 2, 1);

    public static TheoryData<string, Type> Packages => new()
    {
        { "Avalonia",                typeof(Application) },
        { "Avalonia.Controls",       typeof(TextBox) },
        { "Avalonia.Desktop",        typeof(AppBuilderDesktopExtensions) },
        { "Avalonia.Themes.Fluent",  typeof(FluentTheme) },
        { "Avalonia.Headless",       typeof(AvaloniaHeadlessPlatformOptions) },
    };

    /// <summary>Whether <paramref name="actual"/> is at least <paramref name="minimum"/>, as numbers of three parts (the assemblies say 12.2.1.0).</summary>
    internal static bool IsAtLeast(Version actual, Version minimum) =>
        new Version(actual.Major, actual.Minor, Math.Max(actual.Build, 0)) >= new Version(minimum.Major, minimum.Minor, Math.Max(minimum.Build, 0));

    [Theory]
    [InlineData("12.1.1.0", false)]
    [InlineData("12.1.9.0", false)]
    [InlineData("12.2.0.0", false)]
    [InlineData("12.2.0", false)]
    [InlineData("11.3.23.0", false)]
    [InlineData("12.2", false)]       // a version of two parts has no third one: it counts as 12.2.0
    [InlineData("12.2.1.0", true)]    // exactly the minimum, written with four parts as the assemblies write it
    [InlineData("12.2.1", true)]
    [InlineData("12.2.2.0", true)]
    [InlineData("12.3.0.0", true)]
    [InlineData("13.0.0.0", true)]
    [InlineData("12.3", true)]
    [InlineData("13.0", true)]
    public void TheVersionsBeforeTheFix_AreTooOld_AndTheOthersAreNot(string version, bool accepted)
    {
        Assert.Equal(accepted, IsAtLeast(Version.Parse(version), Minimum));
    }

    [Fact]
    public void AMinimumOfTwoParts_CountsAsItsFirstPatch()
    {
        Assert.True(IsAtLeast(new Version(12, 2, 1), new Version(12, 2)));
        Assert.False(IsAtLeast(new Version(12, 1, 9), new Version(12, 2)));
    }

    [Fact]
    public void TheMinimum_IsTheVersionOfTheFix()
    {
        Assert.Equal(new Version(12, 2, 1), Minimum);
    }

    [Theory]
    [MemberData(nameof(Packages))]
    public void Avalonia_IsNotOlderThan_TheVersionThatKeepsTheTextInputMethodAttached(string package, Type fromThePackage)
    {
        var actual = fromThePackage.Assembly.GetName().Version!;

        Assert.True(
            IsAtLeast(actual, Minimum),
            $"{package} is {actual.ToString(3)}, older than {Minimum}. Before 12.2.1 a character made with a dead key (Option+u, then u) " +
            "is not composed in the fields with a list of suggestions (payee, category, tags) after the list has been opened " +
            "(AvaloniaUI/Avalonia#23014). Do not go back to an older version without a workaround in SuggestComboBox (#74).");
    }
}
