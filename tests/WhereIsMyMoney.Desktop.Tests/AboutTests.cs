using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using WhereIsMyMoney.Core.Agents;
using WhereIsMyMoney.Desktop.ViewModels;
using WhereIsMyMoney.Desktop.Views;
using WhereIsMyMoney.Persistence.Repositories;
using static WhereIsMyMoney.Desktop.Tests.LimitedListFieldsTests;

namespace WhereIsMyMoney.Desktop.Tests;

/// <summary>The application name and version, and the "About" popup.</summary>
public class AboutTests
{
    private static MainViewModel CreateMain(TestDatabase db) => db.CreateMainViewModel();

    private static List<TextBlock> VisibleTexts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();

    // ── Name and version ────────────────────────────────────────────────────────

    [Fact]
    public void TheApplicationName_IsWrittenExactlyAsInTheTask()
    {
        Assert.Equal("Where is My Money", AppInfo.Name);
    }

    [Fact]
    public void TheVersion_IsTheOneOfTheBuild_WithoutBuildMetadata()
    {
        var informational = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

        Assert.Equal(informational.Split('+')[0], AppInfo.Version);
        Assert.DoesNotContain('+', AppInfo.Version);
    }

    [Fact]
    public void TheCopyright_IsDefinedOnce_WithTheSymbolTheYearAndTheAuthor()
    {
        Assert.Equal("© 2026 Der grinse Kater", AppInfo.Copyright);
        Assert.StartsWith("\u00A9 ", AppInfo.Copyright);
    }

    [Fact]
    public Task TheApplicationName_IsTheSameInTheAppAndTheWindowAndTheSidebar() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm     = CreateMain(db);
        var window = new MainWindow { DataContext = vm };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        // a run of the tests is Development: the title of the window says so, the name elsewhere does not
        Assert.Equal("Where is My Money (DEV)", window.Title);
        Assert.Contains("Where is My Money", VisibleTexts(window).Select(t => t.Text));
        Assert.DoesNotContain(VisibleTexts(window), t => t.Text == "Where Is My Money");
        return Task.CompletedTask;
    });

    // ── The popup ───────────────────────────────────────────────────────────────

    [Fact]
    public void AboutViewModel_ShowsTheNameAndTheVersion_AndClosesThroughTheCallback()
    {
        var closed = 0;
        var vm = new AboutViewModel(() => closed++);

        Assert.Equal("Where is My Money", vm.Name);
        Assert.Equal($"Version {AppInfo.Version}", vm.VersionText);
        Assert.Equal("© 2026 Der grinse Kater", vm.Copyright);

        vm.CloseCommand.Execute(null);
        Assert.Equal(1, closed);
    }

    [Fact]
    public Task AboutView_ShowsTheIcon_TheNameAndTheVersion() => UiTest.Run(() =>
    {
        var view   = new AboutView { DataContext = new AboutViewModel(() => { }) };
        var window = new Window { Content = view, Width = 500, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var icon = view.GetVisualDescendants().OfType<Image>().Single(i => i.Name == "AppIconImage");
        Assert.NotNull(icon.Source);
        Assert.True(icon.IsEffectivelyVisible);
        var texts = VisibleTexts(view).Select(t => t.Text).ToList();
        Assert.Contains("Where is My Money", texts);
        Assert.Contains($"Version {AppInfo.Version}", texts);
        Assert.Contains("© 2026 Der grinse Kater", texts);
        Assert.Contains(view.GetVisualDescendants().OfType<Button>(), b => b.Name == "AboutCloseButton" && b.IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task AboutView_ShowsTheAuthorLine_UnderTheVersion_InSmallMutedText() => UiTest.Run(() =>
    {
        var view   = new AboutView { DataContext = new AboutViewModel(() => { }) };
        var window = new Window { Content = view, Width = 500, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var version   = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "AppVersionText");
        var copyright = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "AppCopyrightText");
        var button    = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AboutCloseButton");

        Assert.True(copyright.IsEffectivelyVisible);
        Assert.Equal("© 2026 Der grinse Kater", copyright.Text);
        Assert.True(copyright.FontSize < version.FontSize);
        Assert.True(Top(copyright, view) >= Bottom(version, view));          // under the version
        Assert.True(Bottom(copyright, view) <= Top(button, view));           // and above the button
        Assert.InRange(Left(copyright, view) + copyright.Bounds.Width / 2, view.Bounds.Width / 2 - 2, view.Bounds.Width / 2 + 2);   // centred
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheOkButton_ClosesThePopup() => UiTest.Run(() =>
    {
        var closed = 0;
        var view   = new AboutView { DataContext = new AboutViewModel(() => closed++) };
        var window = new Window { Content = view, Width = 500, Height = 500 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var button = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AboutCloseButton");

        button.Command!.Execute(null);

        Assert.Equal(1, closed);
        return Task.CompletedTask;
    });

    // ── Opening it ──────────────────────────────────────────────────────────────

    [Fact]
    public Task ShowAbout_OpensThePopupAsAnOverlay_AndItCanBeClosed() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = CreateMain(db);

        vm.ShowAboutCommand.Execute(null);

        Assert.IsType<AboutViewModel>(vm.ActiveOverlay);
        Assert.True(vm.IsOverlayVisible);

        ((AboutViewModel)vm.ActiveOverlay!).CloseCommand.Execute(null);
        Assert.Null(vm.ActiveOverlay);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Escape_ClosesThePopup() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = CreateMain(db);
        vm.ShowAboutCommand.Execute(null);

        vm.CloseOverlayCommand.Execute(null);

        Assert.Null(vm.ActiveOverlay);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ShowAbout_IsDisabledWhileAnotherOverlayIsOpen_AndEnabledAgainAfterwards() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm = CreateMain(db);
        Assert.True(vm.ShowAboutCommand.CanExecute(null));

        vm.ActiveOverlay = new TagManagementViewModel(db.Tags, () => { });
        Assert.False(vm.ShowAboutCommand.CanExecute(null));

        vm.CloseOverlayCommand.Execute(null);
        Assert.True(vm.ShowAboutCommand.CanExecute(null));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheAboutPopup_IsShownByTheMainWindow() => UiTest.Run(() =>
    {
        using var db = new TestDatabase();
        var vm     = CreateMain(db);
        var window = new MainWindow { DataContext = vm };
        window.DataTemplates.Add(new ViewLocator());   // the application registers it in App.axaml
        window.Show();
        vm.ShowAboutCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(window.GetVisualDescendants().OfType<AboutView>(), v => v.IsEffectivelyVisible);
        Assert.Contains($"Version {AppInfo.Version}", VisibleTexts(window).Select(t => t.Text));
        return Task.CompletedTask;
    });

    // ── The application menu (native, so only its definition can be checked here) ──

    private static string DesktopFile(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "src", "WhereIsMyMoney.Desktop", name)))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "WhereIsMyMoney.Desktop", name));
    }

    [Fact]
    public void TheApplication_IsNamedFromTheOnePlace_AndItsMenuHasTheAboutItem()
    {
        var xaml = DesktopFile("App.axaml");

        // The name replaces the default "Avalonia Application" of the macOS application menu.
        Assert.Contains("Name=\"{x:Static local:AppInfo.Name}\"", xaml);
        Assert.Contains("<NativeMenuItem Header=\"About Where is My Money\" Click=\"OnAboutClick\"/>", xaml);
        Assert.DoesNotContain("Avalonia Application", xaml);
    }

    [Fact]
    public void TheAboutItem_OpensThePopupOfTheMainViewModel()
    {
        var code = DesktopFile("App.axaml.cs");

        Assert.Contains("OnAboutClick", code);
        Assert.Contains("vm.ShowAboutCommand.Execute(null)", code);
    }

    [Fact]
    public void TheVersion_IsNotWrittenInTheProjectFile_ItComesFromTheTags()
    {
        var project = DesktopFile("WhereIsMyMoney.Desktop.csproj");

        Assert.DoesNotContain("<Version>", project);
        Assert.Contains("<IncludeSourceRevisionInInformationalVersion>false</IncludeSourceRevisionInInformationalVersion>", project);
    }
}
