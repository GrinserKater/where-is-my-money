using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The header of the sidebar (#68) shows the app icon, the same image as the About window, in place of the "$" placeholder. The icon
/// has a transparent border (the tile of 824 px lies in a canvas of 1024 px), which the header cuts off with a negative margin, so
/// the tile lies where the old placeholder lay and the header keeps its height.
/// </summary>
public class AppHeaderIconTests
{
    private const double Canvas = 1024, Tile = 824;
    private const double IconSize = 36;

    private static (Window Window, AccountsView View, Border Header, Image Icon) Show(TestDatabase db)
    {
        var vm     = db.CreateMainViewModel();
        var view   = new AccountsView { DataContext = vm };
        var window = new Window { Content = view, Width = 260, Height = 900 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var header = view.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "AppHeader");
        var icon   = header.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "AppHeaderIcon");
        return (window, view, header, icon);
    }

    private static Rect TileOf(Image icon, Control relativeTo)
    {
        var origin = icon.TranslatePoint(new Point(0, 0), relativeTo)!.Value;
        var margin = icon.Bounds.Width * (Canvas - Tile) / 2 / Canvas;
        return new Rect(origin, icon.Bounds.Size).Deflate(margin);
    }

    [Fact]
    public Task TheHeader_ShowsTheAppIcon_AtTheAgreedSize() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var (_, _, _, icon) = Show(db);

        Assert.True(icon.IsEffectivelyVisible);
        Assert.Equal(new Size(IconSize, IconSize), icon.Bounds.Size);
        Assert.IsType<Bitmap>(icon.Source);
        return Task.CompletedTask;
    });

    // The headless platform decodes no pictures (every bitmap is a stand-in), so that the header and the About window show the same
    // image is checked where it is said: the address of the resource in the markup, which must name a file that is in the repository.
    private static string ViewsFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "WhereIsMyMoney.Desktop", "Views", "AccountsView.axaml")))
            dir = dir.Parent;
        return Path.Combine(dir!.FullName, "src", "WhereIsMyMoney.Desktop");
    }

    private static string SourceOf(string axamlFile, string imageName)
    {
        var xaml  = File.ReadAllText(Path.Combine(ViewsFolder(), "Views", axamlFile));
        var match = System.Text.RegularExpressions.Regex.Match(
            xaml, "<Image\\s+x:Name=\"" + imageName + "\"\\s+Source=\"(?<source>[^\"]+)\"");
        Assert.True(match.Success, $"{imageName} in {axamlFile}");
        return match.Groups["source"].Value;
    }

    [Fact]
    public void TheHeader_ShowsTheSameImage_AsTheAboutWindow_AFileOfTheApp()
    {
        var header = SourceOf("AccountsView.axaml", "AppHeaderIcon");
        var about  = SourceOf("AboutView.axaml", "AppIconImage");

        Assert.Equal(about, header);
        const string prefix = "avares://WhereIsMyMoney.Desktop/";
        Assert.StartsWith(prefix, header);
        Assert.True(File.Exists(Path.Combine(ViewsFolder(), header[prefix.Length..].Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public Task TheIcon_IsScaledWithTheBestQuality_SoItIsNotBlurred() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var (_, _, _, icon) = Show(db);

        Assert.Equal(BitmapInterpolationMode.HighQuality, RenderOptions.GetBitmapInterpolationMode(icon));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ThePlaceholder_IsGone() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var (_, _, header, _) = Show(db);

        var texts = header.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();

        Assert.DoesNotContain("$", texts);
        Assert.Contains(AppInfo.Name, texts);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTileOfTheIcon_LiesWhereThePlaceholderLay_AndIsAboutAsLarge() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var (_, _, header, icon) = Show(db);

        var tile = TileOf(icon, header);

        // the padding of the header is 16 px on the left and 20 px at the top; the old placeholder was 30 px
        Assert.Equal(16, tile.Left, 1.0);
        Assert.Equal(20, tile.Top, 1.0);
        Assert.Equal(IconSize * Tile / Canvas, tile.Width, 0.1);
        Assert.InRange(tile.Width, 28, 31);
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTitle_IsCentredOnTheTile_AndTheHeaderKeepsItsHeight() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var (_, _, header, icon) = Show(db);
        var title = header.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == AppInfo.Name);

        var tile       = TileOf(icon, header);
        var titleBox   = new Rect(title.TranslatePoint(new Point(0, 0), header)!.Value, title.Bounds.Size);

        Assert.Equal(tile.Center.Y, titleBox.Center.Y, 1.0);
        Assert.Equal(64, header.Bounds.Height);   // 20 + 30 (the old placeholder) + 14
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheTitle_KeepsItsDistanceFromTheTile() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var (_, _, header, icon) = Show(db);
        var title = header.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == AppInfo.Name);

        var tile  = TileOf(icon, header);
        var left  = title.TranslatePoint(new Point(0, 0), header)!.Value.X;

        Assert.Equal(10, left - tile.Right, 1.0);
        return Task.CompletedTask;
    });
}
