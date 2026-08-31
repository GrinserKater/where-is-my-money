using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    [ObservableProperty]
    public partial string Greeting { get; set; } = "Welcome to Avalonia!";
}
