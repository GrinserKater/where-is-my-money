using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using static WhereIsMyMoney.Desktop.Tests.LimitedListFieldsTests;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>
/// The test data and the production data are kept apart (#56), and the user can tell which one a window is on: in Development
/// the title of the main window says "(DEV)" and the About window shows the data folder; Production looks as it did.
/// </summary>
public class DevIndicatorTests
{
    private const string DevFolder = "/Users/someone/Library/Application Support/WhereIsMyMoney.Dev";

    // ── The title of the window ─────────────────────────────────────────────────

    [Fact]
    public void TheTitle_OfDevelopment_SaysDev_AndTheTitleOfProduction_IsTheName()
    {
        Assert.Equal("Where is My Money (DEV)", AppInfo.TitleFor(AppEnvironment.Development));
        Assert.Equal("Where is My Money", AppInfo.TitleFor(AppEnvironment.Production));
    }

    [Fact]
    public void TheWindowTitle_IsTheTitleOfTheEnvironmentOfThisRun()
    {
        Assert.Equal(AppInfo.TitleFor(AppInfo.Environment), AppInfo.WindowTitle);
        Assert.Equal("Where is My Money (DEV)", AppInfo.WindowTitle);   // a run of the tests is Development
    }

    [Fact]
    public Task TheMainWindow_ShowsTheTitleOfTheEnvironment_AndTheSidebarShowsTheName() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var window = new MainWindow { DataContext = db.CreateMainViewModel() };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("Where is My Money (DEV)", window.Title);
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
        Assert.Contains("Where is My Money", texts);
        Assert.DoesNotContain(texts, t => t is not null && t.Contains("(DEV)"));
        return Task.CompletedTask;
    });

    [Fact]
    public void TheMainWindow_TakesItsTitleFromTheWindowTitle()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "WhereIsMyMoney.Desktop")))
            dir = dir.Parent;
        var xaml = File.ReadAllText(Path.Combine(dir!.FullName, "src", "WhereIsMyMoney.Desktop", "Views", "MainWindow.axaml"));

        Assert.Contains("Title=\"{x:Static app:AppInfo.WindowTitle}\"", xaml);
    }

    // ── The view model of the About window ──────────────────────────────────────

    [Fact]
    public void AboutViewModel_InDevelopment_ShowsTheDataFolder()
    {
        var vm = new AboutViewModel(() => { }, AppEnvironment.Development, DevFolder);

        Assert.True(vm.ShowDataFolder);
        Assert.Equal($"Test data: {DevFolder}", vm.DataFolderText);
    }

    [Fact]
    public void AboutViewModel_InProduction_ShowsNoDataFolder()
    {
        var vm = new AboutViewModel(() => { }, AppEnvironment.Production, "/Users/someone/Library/Application Support/WhereIsMyMoney");

        Assert.False(vm.ShowDataFolder);
    }

    [Fact]
    public void AboutViewModel_ByDefault_UsesTheEnvironmentAndTheDataFolderOfThisRun()
    {
        var vm = new AboutViewModel(() => { });

        Assert.Equal(AppInfo.Environment == AppEnvironment.Development, vm.ShowDataFolder);
        Assert.Equal($"Test data: {Services.AppDataFolder.Current}", vm.DataFolderText);
    }

    // ── The About window ────────────────────────────────────────────────────────

    private static (AboutView View, Window Window) Show(AboutViewModel vm)
    {
        var view   = new AboutView { DataContext = vm };
        var window = new Window { Content = view, Width = 500, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, window);
    }

    private static TextBlock Named(Control root, string name) =>
        root.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == name);

    [Fact]
    public Task About_InDevelopment_ShowsTheDataFolder_UnderTheAuthorLine_AboveTheButton() => UiTest.Run(() =>
    {
        var (view, _) = Show(new AboutViewModel(() => { }, AppEnvironment.Development, DevFolder));
        var line      = Named(view, "AppDataFolderText");
        var copyright = Named(view, "AppCopyrightText");
        var button    = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AboutCloseButton");

        Assert.True(line.IsEffectivelyVisible);
        Assert.Equal($"Test data: {DevFolder}", line.Text);
        Assert.True(line.FontSize < copyright.FontSize);
        Assert.True(Top(line, view) >= Bottom(copyright, view));
        Assert.True(Bottom(line, view) <= Top(button, view));
        Assert.Equal(view.Bounds.Width / 2, Left(line, view) + line.Bounds.Width / 2, 2);
        return Task.CompletedTask;
    });

    [Fact]
    public Task About_ALongPath_WrapsInsideTheWindow() => UiTest.Run(() =>
    {
        var longFolder = "/Users/someone/Library/Application Support/" + string.Join("/", Enumerable.Repeat("a-rather-long-folder-name", 5)) + "/WhereIsMyMoney.Dev";
        var (view, _) = Show(new AboutViewModel(() => { }, AppEnvironment.Development, longFolder));
        var line   = Named(view, "AppDataFolderText");
        var border = view.GetVisualDescendants().OfType<Border>().First(b => b.Width == 340);

        Assert.True(line.Bounds.Height > line.FontSize * 2, "the long path is on several lines");
        Assert.True(Left(line, view) >= Left(border, view));
        Assert.True(Left(line, view) + line.Bounds.Width <= Left(border, view) + border.Bounds.Width);
        return Task.CompletedTask;
    });

    [Fact]
    public Task About_InProduction_ShowsNoDataFolder_AndKeepsTheRest() => UiTest.Run(() =>
    {
        var (view, _) = Show(new AboutViewModel(() => { }, AppEnvironment.Production, "/Users/someone/Library/Application Support/WhereIsMyMoney"));

        Assert.False(Named(view, "AppDataFolderText").IsEffectivelyVisible);
        Assert.Equal("Where is My Money", Named(view, "AppNameText").Text);
        Assert.Equal($"Version {AppInfo.Version}", Named(view, "AppVersionText").Text);
        Assert.Equal("© 2026 Der grinse Kater", Named(view, "AppCopyrightText").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task About_TheNameIsTheNameInEitherEnvironment() => UiTest.Run(() =>
    {
        foreach (var environment in new[] { AppEnvironment.Development, AppEnvironment.Production })
        {
            var (view, _) = Show(new AboutViewModel(() => { }, environment, DevFolder));
            Assert.Equal("Where is My Money", Named(view, "AppNameText").Text);
        }
        return Task.CompletedTask;
    });
}
