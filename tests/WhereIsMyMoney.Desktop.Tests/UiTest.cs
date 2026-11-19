using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;

namespace WhereIsMyMoney.Desktop.Tests;

public class TestApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());
}

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

internal static class UiTest
{
    private static readonly HeadlessUnitTestSession Session =
        HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));

    public static Task Run(Func<Task> body) =>
        Session.Dispatch(async () => { await body(); return true; }, CancellationToken.None);
}
