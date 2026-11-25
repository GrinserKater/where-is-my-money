using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;
using WhereIsMyMoney.Core.Models;
using WhereIsMyMoney.Desktop.ViewModels;

namespace WhereIsMyMoney.Desktop.Views;

/// <summary>
/// Picks one colour of the <see cref="ColorPalette"/> or none. Used by every dialog that has a colour
/// (accounts, transactions); bind <see cref="SelectedColor"/> to the colour (null means no colour).
/// </summary>
public partial class ColorPicker : UserControl
{
    public static readonly StyledProperty<string?> SelectedColorProperty =
        AvaloniaProperty.Register<ColorPicker, string?>(
            nameof(SelectedColor), defaultBindingMode: BindingMode.TwoWay);

    private readonly List<ColorSwatchViewModel> _swatches = [];

    public string? SelectedColor
    {
        get => GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, value);
    }

    public ColorPicker()
    {
        InitializeComponent();

        foreach (var hex in ColorPalette.Colors)
        {
            var color = hex;
            _swatches.Add(new ColorSwatchViewModel(hex, new RelayCommand(() => SelectedColor = color)));
        }
        Swatches.ItemsSource = _swatches;
        UpdateSelection();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == SelectedColorProperty)
            UpdateSelection();
    }

    private void UpdateSelection()
    {
        foreach (var swatch in _swatches)
            swatch.IsSelected = string.Equals(swatch.Hex, SelectedColor, StringComparison.OrdinalIgnoreCase);

        NoColorRing.IsVisible = string.IsNullOrEmpty(SelectedColor);
    }

    private void NoColorButton_Click(object? sender, RoutedEventArgs e) => SelectedColor = null;
}
