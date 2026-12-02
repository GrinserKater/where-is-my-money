using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Desktop.Services;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>
/// The "About" popup: the name, the icon, the version and the author line of the application; in Development also the folder
/// of the test data. The environment and the folder are those of this run unless they are given (the tests give them).
/// </summary>
public partial class AboutViewModel(Action onClose, AppEnvironment? environment = null, string? dataFolder = null) : ViewModelBase
{
    public string Name        => AppInfo.Name;
    public string VersionText => $"Version {AppInfo.Version}";
    public string Copyright   => AppInfo.Copyright;

    /// <summary>Only the test data is marked: the production app looks as it did.</summary>
    public bool   ShowDataFolder => (environment ?? AppInfo.Environment) == AppEnvironment.Development;
    public string DataFolderText => $"Test data: {dataFolder ?? AppDataFolder.Current}";

    [RelayCommand]
    private void Close() => onClose();
}
