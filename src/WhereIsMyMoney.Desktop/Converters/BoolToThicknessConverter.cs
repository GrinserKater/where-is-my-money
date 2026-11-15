using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;

namespace WhereIsMyMoney.Desktop.Converters;

public sealed class BoolToThicknessConverter : IValueConverter
{
    public static readonly BoolToThicknessConverter ChildIndent = new(
        whenTrue:  new Thickness(20, 0, 0, 2),
        whenFalse: new Thickness(0,  6, 0, 2));

    private readonly Thickness _whenTrue;
    private readonly Thickness _whenFalse;

    private BoolToThicknessConverter(Thickness whenTrue, Thickness whenFalse)
    {
        _whenTrue  = whenTrue;
        _whenFalse = whenFalse;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? _whenTrue : _whenFalse;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
