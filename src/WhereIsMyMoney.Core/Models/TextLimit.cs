namespace WhereIsMyMoney.Core.Models;

/// <summary>Cutting a text that is longer than the limit of its field; used wherever a text is stored, so that all of them cut alike.</summary>
public static class TextLimit
{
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
