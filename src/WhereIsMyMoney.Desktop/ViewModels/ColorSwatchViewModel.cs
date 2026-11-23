using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace WhereIsMyMoney.Desktop.ViewModels;

/// <summary>One colour of the palette in the colour picker.</summary>
public partial class ColorSwatchViewModel(string hex, ICommand selectCommand) : ObservableObject
{
    public string   Hex           { get; } = hex;
    public ICommand SelectCommand { get; } = selectCommand;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
