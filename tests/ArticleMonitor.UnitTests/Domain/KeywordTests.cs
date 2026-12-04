using ArticleMonitor.Domain.Keywords;

namespace ArticleMonitor.UnitTests.Domain;

public class KeywordTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_keyword_is_pending_until_its_term_cloud_exists()
    {
        KeywordText.TryCreate("Inflação", out var text);
        KeywordDescription.TryCreate("Preços ao consumidor no Brasil", out var description);

        var keyword = Keyword.Register(text!, description, Now);

        Assert.Equal(KeywordStatus.Pending, keyword.Status);
        Assert.Equal(("Inflação", "inflacao"), (keyword.Text, keyword.ComparisonKey));
        Assert.Equal("Preços ao consumidor no Brasil", keyword.Description);
        Assert.Equal(Now, keyword.RegisteredAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \n\u200B ")]
    public void A_blank_description_means_none(string? raw)
    {
        Assert.True(KeywordDescription.TryCreate(raw, out var description));
        Assert.Null(description);
    }

    [Fact]
    public void Description_is_sanitized() =>
        Assert.Equal(
            "Inteligência artificial, não o verbo",
            Description(" Inteligência\n artificial,\u202E não o verbo "));

    [Fact]
    public void Description_over_the_limit_is_rejected()
    {
        Assert.NotNull(Description(new string('a', KeywordDescription.MaxLength)));
        Assert.False(KeywordDescription.TryCreate(new string('a', KeywordDescription.MaxLength + 1), out _));
    }

    private static string? Description(string raw) =>
        KeywordDescription.TryCreate(raw, out var description) ? description?.Value : throw new ArgumentException(raw);
}
