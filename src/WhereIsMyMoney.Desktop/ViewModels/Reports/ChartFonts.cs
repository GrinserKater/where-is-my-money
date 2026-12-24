using Avalonia.Platform;
using SkiaSharp;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>The font of the application (Manrope) for the texts that a chart draws itself; the chart does not take it from the window.</summary>
/// <remarks>
/// The file of a font is read once, but every call makes a face of its own: a chart that is closed disposes the paints that it drew with, and
/// a paint disposes its face, so a face that two charts share is dead for the chart that is opened next.
/// </remarks>
internal static class ChartFonts
{
    private static SKData? _regular;
    private static SKData? _medium;

    /// <summary>A new face for the names on the axis; null (the default face of the library) when the font cannot be read.</summary>
    public static SKTypeface? NewRegular() => Face(ref _regular, "Manrope-Regular.ttf");

    /// <summary>A new face for the labels at the end of the bars; null (the default face of the library) when the font cannot be read.</summary>
    public static SKTypeface? NewMedium() => Face(ref _medium, "Manrope-Medium.ttf");

    private static SKTypeface? Face(ref SKData? cache, string file)
    {
        cache ??= Read(file);   // a failure is not remembered: the font can be read once the application is running
        return cache is null ? null : SKTypeface.FromData(cache);
    }

    private static SKData? Read(string file)
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri($"avares://WhereIsMyMoney.Desktop/Assets/Fonts/{file}"));
            return SKData.Create(stream);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
