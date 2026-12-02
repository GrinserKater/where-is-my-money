namespace WhereIsMyMoney.Desktop;

/// <summary>
/// Which data the app works on (#56): the production app (built for a macOS runtime, the one in "Applications") has its own
/// permanent data; every other run (Rider, <c>dotnet run</c>, the terminal) uses the test data.
/// </summary>
public enum AppEnvironment
{
    /// <summary>The test data; the default, so a run from the development tools can never touch the production data.</summary>
    Development,

    /// <summary>The production data; only a build for a macOS runtime is marked so.</summary>
    Production,
}
