using System.Globalization;

namespace WhereIsMyMoney.ViewModels;

/// <summary>Reading an amount as the user types it on a phone: a comma or a dot may be the decimal separator.</summary>
public static class AmountInput
{
    /// <summary>
    /// Reads <paramref name="text"/>: spaces are ignored and the separator that comes last is the decimal one (the other kind, if there is
    /// any, only groups the digits). An empty text is not an amount.
    /// </summary>
    public static bool TryRead(string? text, out decimal value)
    {
        value = 0;
        var digits = new string((text ?? string.Empty).Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (digits.Length == 0)
            return false;

        var lastComma = digits.LastIndexOf(',');
        var lastDot   = digits.LastIndexOf('.');
        var separator = lastComma > lastDot ? ',' : '.';
        var other     = separator == ',' ? '.' : ',';

        digits = digits.Replace(other.ToString(), string.Empty);
        if (digits.Count(c => c == separator) > 1)
            return false;

        digits = digits.Replace(separator, '.');
        return decimal.TryParse(digits, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }
}
