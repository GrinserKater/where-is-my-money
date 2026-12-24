using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace WhereIsMyMoney.Desktop.ViewModels.Reports;

/// <summary>How the reports show their figures: as a list or as a chart. One choice for all of them, so it stays when another report is opened.</summary>
public sealed partial class ReportDisplay : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsList))]
    public partial bool IsChart { get; set; }

    public bool IsList => !IsChart;

    [RelayCommand]
    private void ShowList() => IsChart = false;

    [RelayCommand]
    private void ShowChart() => IsChart = true;
}
