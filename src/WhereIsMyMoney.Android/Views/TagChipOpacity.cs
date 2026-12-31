using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace WhereIsMyMoney.Android.Views;

/// <summary>A tag that is archived is shown dimmed on the chips of a transaction.</summary>
public sealed class TagChipOpacity : IValueConverter
{
    public static readonly TagChipOpacity Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is true ? 0.5 : 1.0;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
