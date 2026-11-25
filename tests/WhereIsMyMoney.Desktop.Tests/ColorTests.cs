using Avalonia.Controls;
using Avalonia.Media;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The palette and the mixing of a colour into a background.</summary>
public class ColorTests
{
    [Fact]
    public void ThePalette_HasTheEightColours_InTheUsualOrder_AllValidAndUnique()
    {
        Assert.Equal(
            ["#7C6AF7", "#5B8CF5", "#3ECFB2", "#4CAF50", "#F5C542", "#F5822A", "#EF5350", "#C96FDD"],
            ColorPalette.Colors);
        Assert.All(ColorPalette.Colors, hex => Assert.True(Color.TryParse(hex, out _), hex));
        Assert.Equal(ColorPalette.Colors.Count, ColorPalette.Colors.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Blend_MixesTheAccentIntoTheBase_AndReturnsAnOpaqueColour()
    {
        // 26 × 0.88 + 239 × 0.12 = 51.56 → 0x34, 26 × 0.88 + 83 × 0.12 = 32.84 → 0x21, 36 × 0.88 + 80 × 0.12 = 41.28 → 0x29
        Assert.Equal("#342129", ColorTint.Blend("#1A1A24", "#EF5350", 0.12));
    }

    [Fact]
    public void Blend_WithoutAnAccent_ReturnsTheBase()
    {
        Assert.Equal("#1A1A24", ColorTint.Blend("#1A1A24", null, 0.12));
        Assert.Equal("#1A1A24", ColorTint.Blend("#1A1A24", "", 0.12));
        Assert.Equal("#1A1A24", ColorTint.Blend("#1A1A24", "  ", 0.12));
    }

    [Fact]
    public void Blend_WithAnUnreadableColour_ReturnsTheBase()
    {
        Assert.Equal("#1A1A24", ColorTint.Blend("#1A1A24", "not a colour", 0.12));
    }

    [Fact]
    public void Blend_AtTheExtremes_GivesTheBaseOrTheAccent_AndClampsTheStrength()
    {
        Assert.Equal("#1A1A24", ColorTint.Blend("#1A1A24", "#EF5350", 0));
        Assert.Equal("#EF5350", ColorTint.Blend("#1A1A24", "#EF5350", 1));
        Assert.Equal("#1A1A24", ColorTint.Blend("#1A1A24", "#EF5350", -3));
        Assert.Equal("#EF5350", ColorTint.Blend("#1A1A24", "#EF5350", 7));
    }

    [Fact]
    public void Blend_IsCaseInsensitiveAboutTheAccent()
    {
        Assert.Equal(ColorTint.Blend("#1A1A24", "#EF5350", 0.12), ColorTint.Blend("#1A1A24", "#ef5350", 0.12));
    }

    [Fact]
    public void EveryPaletteColour_GivesADifferentTint()
    {
        var tints = ColorPalette.Colors.Select(c => ColorTint.Blend("#1A1A24", c, 0.12)).ToList();

        Assert.Equal(tints.Count, tints.Distinct().Count());
        Assert.DoesNotContain("#1A1A24", tints);
    }
}
