using Android.App;
using Android.Content.PM;
using Avalonia.Android;

namespace WhereIsMyMoney.Android;

/// <summary>The one screen of the app on the system side; what it shows is Avalonia's.</summary>
[Activity(
    Label = "Where is My Money",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
}
