using System;
using System.IO;

namespace WhereIsMyMoney.Android.Services;

/// <summary>
/// Where the app keeps its data: the private storage of the app on the phone (the standard .NET folder of the local data; no other app
/// can read it). The name of the folder is the one of the desktop app.
/// </summary>
internal static class AppDataFolder
{
    public static string Current { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhereIsMyMoney");

    public static string DatabasePath { get; } = Path.Combine(Current, "data.db");
}
