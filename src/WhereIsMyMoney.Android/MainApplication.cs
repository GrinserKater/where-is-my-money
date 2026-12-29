using Android.App;
using Android.Runtime;
using Avalonia.Android;

namespace WhereIsMyMoney.Android;

/// <summary>The Android application: it starts Avalonia with <see cref="App"/>.</summary>
[Application]
public class MainApplication : AvaloniaAndroidApplication<App>
{
    protected MainApplication(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
    {
    }
}
