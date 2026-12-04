using WhereIsMyMoney.Core.Models;

namespace WhereIsMyMoney.Core.Tests;

/// <summary>Cutting a text that is longer than the limit of its field.</summary>
public class TextLimitTests
{
    [Theory]
    [InlineData("abc", 5, "abc")]
    [InlineData("abcde", 5, "abcde")]
    [InlineData("abc  ", 5, "abc  ")]       // a text that fits is not touched
    [InlineData("abcdef", 5, "abcde")]
    [InlineData("abc def", 4, "abc")]       // no space is left at the cut
    [InlineData("abcdef", 0, "abcdef")]     // 0 means no limit
    [InlineData("", 3, "")]
    public void Cut_KeepsTheTextWithinTheLimit(string text, int max, string expected)
    {
        Assert.Equal(expected, TextLimit.Cut(text, max));
    }

    [Fact]
    public void Cut_NeverCutsAnEmojiInTwo()
    {
        // "ab" + a surrogate pair (two UTF-16 units): a cut after 3 units would leave half of it
        var text = "ab\U0001F600cd";

        Assert.Equal("ab", TextLimit.Cut(text, 3));
        Assert.Equal("ab\U0001F600", TextLimit.Cut(text, 4));
    }
}
