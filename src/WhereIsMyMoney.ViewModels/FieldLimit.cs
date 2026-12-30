using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.ViewModels;

/// <summary>
/// What a field with a limit on its length says: the wording of the message under the field. It is the wording of the desktop app, so the
/// two apps say the same thing.
/// </summary>
public static class FieldLimit
{
    /// <summary>
    /// The message for a text of <paramref name="length"/> in a field limited to <paramref name="max"/>, or null while the text is
    /// shorter than the limit (or there is no limit). A text longer than the limit says how long it is.
    /// </summary>
    public static string? Message(int length, int max)
    {
        if (max <= 0 || length < max)
            return null;

        return length == max
            ? $"Max {max} chars. Longer text will be cut."
            : $"Max {max} chars (now {length}). Longer text will be cut.";
    }

    /// <summary>The text cut to <paramref name="max"/> characters (0 means no limit): an emoji is never cut in two.</summary>
    public static string Cut(string text, int max) => TextLimit.Cut(text, max);
}
