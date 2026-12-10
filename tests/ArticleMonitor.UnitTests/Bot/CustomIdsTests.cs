using ArticleMonitor.Bot.Commands;

namespace ArticleMonitor.UnitTests.Bot;

public class CustomIdsTests
{
    // Discord's limit for a custom id.
    private const int MaxCustomIdLength = 100;

    [Fact]
    public void A_search_page_reads_back_what_it_wrote()
    {
        var page = new SearchPageId(int.MaxValue, 100, long.MaxValue);
        var customId = page.ToCustomId();

        Assert.True(SearchPageId.TryParse(customId[SearchPageId.Prefix.Length..], out var parsed));
        Assert.Equal(page, parsed);
        Assert.True(customId.Length <= MaxCustomIdLength);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1:60")]
    [InlineData("1:60:5:9")]
    [InlineData("0:60:5")]
    [InlineData("1:101:5")]
    [InlineData("1:-1:5")]
    [InlineData("1:60:0")]
    [InlineData("1:60:x")]
    [InlineData(" 1:60:5")]
    [InlineData("1:60:99999999999999999999")]
    public void A_malformed_search_page_is_refused(string? captured) =>
        Assert.False(SearchPageId.TryParse(captured, out _));

    [Theory]
    [InlineData("12", true, 12)]
    [InlineData("0", false, 0)]
    [InlineData("-3", false, 0)]
    [InlineData("1e3", false, 0)]
    [InlineData(null, false, 0)]
    public void A_keyword_button_carries_a_positive_id(string? captured, bool valid, int expected)
    {
        Assert.Equal(valid, CustomIds.TryParsePositive(captured, out var id));
        if (valid) Assert.Equal(expected, id);
    }

    [Fact]
    public void A_keyword_button_writes_its_id_after_the_prefix() =>
        Assert.Equal("keyword-remove:42", CustomIds.For(CustomIds.KeywordRemove, 42));
}
