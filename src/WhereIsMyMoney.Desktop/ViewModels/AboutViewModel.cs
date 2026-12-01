using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>The "About" popup: the name, the icon, the version and the author line of the application.</summary>
public partial class AboutViewModel(Action onClose) : ViewModelBase
{
    public string Name        => AppInfo.Name;
    public string VersionText => $"Version {AppInfo.Version}";
    public string Copyright   => AppInfo.Copyright;

    [RelayCommand]
    private void Close() => onClose();
}
