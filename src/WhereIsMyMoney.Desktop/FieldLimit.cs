namespace WhereIsMyMoney.Desktop;

/// <summary>
/// What every field with a limit on its length says and does (#41): the wording of the message under the field and the way a
/// text that is too long is cut. One place, so the dialogs and the list windows cannot drift apart.
/// </summary>
public static class FieldLimit
{
    /// <summary>
    /// The message for a text of <paramref name="length"/> in a field limited to <paramref name="max"/>, or null while the text is
    /// shorter than the limit (or there is no limit). A text longer than the limit (stored before it was lowered) says how long it is.
    /// </summary>
    public static string? Message(int length, int max)
    {
        if (max <= 0 || length < max)
            return null;

        return length == max
            ? $"Max {max} chars. Longer text will be cut."
            : $"Max {max} chars (now {length}). Longer text will be cut.";
    }

    /// <summary>
    /// The text cut to <paramref name="max"/> characters (0 means no limit): an emoji is never cut in two and no spaces are
    /// left at the cut.
    /// </summary>
    public static string Cut(string text, int max)
    {
        if (max <= 0 || text.Length <= max)
            return text;

        var length = char.IsHighSurrogate(text[max - 1]) ? max - 1 : max;
        return text[..length].TrimEnd();
    }
}
