using System.Diagnostics;

namespace WhereIsMyMoney.Desktop.Services;

/// <summary>Shows the file in the Finder of macOS, with the file selected.</summary>
public sealed class FinderFileRevealer : IFileRevealer
{
    /// <summary>The arguments of "open" that select the file in the Finder. They are passed one by one, never through a shell.</summary>
    public static IReadOnlyList<string> Arguments(string path) => ["-R", path];

    public void Reveal(string path)
    {
        var start = new ProcessStartInfo("open") { UseShellExecute = false };
        foreach (var argument in Arguments(path))
            start.ArgumentList.Add(argument);

        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // There is no Finder to show it in (another system): nothing else can be done with a log.
        }
    }
}
