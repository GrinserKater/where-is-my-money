namespace WhereIsMyMoney.Desktop.Services;

/// <summary>Shows a file in the file manager of the system ("Show in Finder"); kept apart from the window so that the view models can be tested.</summary>
public interface IFileRevealer
{
    void Reveal(string path);
}
