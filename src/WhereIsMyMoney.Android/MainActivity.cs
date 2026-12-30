using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace WhereIsMyMoney.Android;

/// <summary>
/// The one screen of the app on the system side; what it shows is Avalonia's. It has no label of its own: the name of the app (the one in the
/// manifest, which differs between a Debug and a Release build) is the name under the icon.
/// </summary>
[Activity(
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
}
