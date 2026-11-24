namespace WhereIsMyMoney.Desktop.Search;

/// <summary>A piece of a text: dimmed or not, and whether it is what the user searched for.</summary>
public sealed record TextPart(string Text, bool IsDimmed = false, bool IsMatch = false);

public static class TextHighlighter
{
    /// <summary>
    /// Splits the text into pieces, marking every occurrence of any of the words (case-insensitive). Overlapping or
    /// touching occurrences become one piece. Without words (or text) the result is the text as one piece.
    /// </summary>
    public static IReadOnlyList<TextPart> Split(string text, IReadOnlyList<string> words, bool dimmed = false)
    {
        if (string.IsNullOrEmpty(text)) return [];

        var ranges = new List<(int Start, int End)>();
        foreach (var word in words.Where(w => !string.IsNullOrEmpty(w)))
        {
            var index = 0;
            while ((index = text.IndexOf(word, index, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                ranges.Add((index, index + word.Length));
                index += word.Length;
            }
        }
        if (ranges.Count == 0) return [new TextPart(text, dimmed)];

        ranges.Sort();
        var merged = new List<(int Start, int End)> { ranges[0] };
        foreach (var (start, end) in ranges.Skip(1))
        {
            var last = merged[^1];
            if (start <= last.End) merged[^1] = (last.Start, Math.Max(last.End, end));
            else merged.Add((start, end));
        }

        var parts  = new List<TextPart>();
        var cursor = 0;
        foreach (var (start, end) in merged)
        {
            if (start > cursor) parts.Add(new TextPart(text[cursor..start], dimmed));
            parts.Add(new TextPart(text[start..end], dimmed, IsMatch: true));
            cursor = end;
        }
        if (cursor < text.Length) parts.Add(new TextPart(text[cursor..], dimmed));
        return parts;
    }
}
