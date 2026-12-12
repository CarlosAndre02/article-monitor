using System.Globalization;
using ArticleMonitor.Bot.Presentation;
using CsCheck;

namespace ArticleMonitor.UnitTests.Bot;

public class DiscordTextTests
{
    // Markdown, mentions, masked links, controls, bidi, zero-width, line breaks and an emoji (two chars).
    private static readonly string[] Pieces =
    [
        "a", "Ç", " ", "*", "_", "`", "[", "]", "(", ")", "<", ">", "@", "\\", "\n", "\t", "\u0000", "\u202E",
        "\u200B", "😀",
    ];

    [Theory]
    [InlineData("**negrito**", "\\*\\*negrito\\*\\*")]
    [InlineData("[clique](https://evil.example)", "\\[clique\\]\\(https://evil.example\\)")]
    [InlineData("<@123> e @everyone", "\\<@123\\> e @everyone")]
    [InlineData("# título > citação - item", "\\# título \\> citação \\- item")]
    [InlineData("a\\b", "a\\\\b")]
    public void Markdown_is_escaped(string text, string expected) =>
        Assert.Equal(expected, DiscordText.Safe(text, 200));

    [Theory]
    [InlineData("Inflação\u202E sobe\u200B", "Inflação sobe")]
    [InlineData("  linha\num\r\nlinha\tdois\u0000 ", "linha um linha dois")]
    public void Invisible_characters_go_and_the_text_takes_a_single_line(string text, string expected) =>
        Assert.Equal(expected, DiscordText.Safe(text, 200));

    [Fact]
    public void A_text_within_the_limit_is_kept_whole()
    {
        var text = new string('a', 50);

        Assert.Equal(text, DiscordText.Safe(text, 50));
    }

    [Fact]
    public void A_long_text_ends_with_an_ellipsis_within_the_limit() =>
        Assert.Equal(new string('a', 9) + "…", DiscordText.Safe(new string('a', 20), 10));

    [Fact]
    public void A_cut_never_leaves_half_an_escape() =>
        Assert.Equal("aaaaaaaa…", DiscordText.Safe("aaaaaaaa*bbb", 10));

    [Fact]
    public void A_plain_text_keeps_its_markdown_and_drops_invisible_characters() =>
        Assert.Equal("bbc-brasil *g1* [x]", DiscordText.Plain("bbc-brasil\u200B\n*g1*\u202E [x]", 200));

    [Fact]
    public void A_long_plain_text_ends_with_an_ellipsis_within_the_limit() =>
        Assert.Equal("aaaaaaaa*…", DiscordText.Plain("aaaaaaaa*bbb", 10));

    [Fact]
    public void A_safe_text_is_never_longer_than_its_limit_nor_has_an_invisible_character() =>
        Gen.Int[0, Pieces.Length - 1].Select(index => Pieces[index]).Array[0, 80].Select(string.Concat)
            .Select(Gen.Int[1, 60])
            .Sample(
                (text, maxLength) =>
                {
                    var safe = DiscordText.Safe(text, maxLength);
                    var kept = safe.TrimEnd('…');

                    Assert.True(safe.Length <= maxLength);
                    Assert.DoesNotContain(safe, character => CharUnicodeInfo.GetUnicodeCategory(character)
                        is UnicodeCategory.Control or UnicodeCategory.Format);
                    Assert.False(kept.Length > 0 && char.IsHighSurrogate(kept[^1]));
                    Assert.False(EndsWithLoneBackslash(kept));
                },
                iter: 2_000);

    // An odd run of backslashes at the end would escape what follows it.
    private static bool EndsWithLoneBackslash(string text) =>
        text.Reverse().TakeWhile(character => character == '\\').Count() % 2 == 1;
}
