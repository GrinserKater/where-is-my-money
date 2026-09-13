using System.Globalization;
using Avalonia.Data.Converters;

namespace WhereIsMyMoney.Desktop.Converters;

public class ToUpperConverter : IValueConverter
{
    public static readonly ToUpperConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string s ? s.ToUpperInvariant() : value;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotImplementedException();
}
