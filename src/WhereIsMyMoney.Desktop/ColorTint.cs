using Avalonia.Media;

namespace WhereIsMyMoney.Desktop;

public static class ColorTint
{
    /// <summary>
    /// Mixes <paramref name="strength"/> (0..1) of the accent colour into the base colour and returns an opaque
    /// "#RRGGBB". Without an accent, or with one that cannot be read, the base colour is returned unchanged.
    /// </summary>
    public static string Blend(string baseHex, string? accentHex, double strength)
    {
        if (string.IsNullOrWhiteSpace(accentHex)
            || !Color.TryParse(baseHex, out var back)
            || !Color.TryParse(accentHex, out var accent))
            return baseHex;

        var s = Math.Clamp(strength, 0d, 1d);
        byte Mix(byte from, byte to) => (byte)Math.Round(from * (1 - s) + to * s, MidpointRounding.AwayFromZero);

        return $"#{Mix(back.R, accent.R):X2}{Mix(back.G, accent.G):X2}{Mix(back.B, accent.B):X2}";
    }
}
