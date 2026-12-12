using ArticleMonitor.Sources.G1;

namespace ArticleMonitor.Sources.Tests.G1;

public class G1SourceModuleTests
{
    [Fact]
    public void Declares_g1_in_portuguese_on_the_g1_and_ge_hosts()
    {
        var definition = G1SourceModule.SourceDefinition;

        Assert.Equal("g1", definition.Key.Value);
        Assert.Equal("pt-BR", definition.Language);
        Assert.Equal(["g1.globo.com", "ge.globo.com"], definition.AllowedHosts);
    }

    [Fact]
    public void Follows_the_g1_section_feeds_and_the_ge_football_and_combat_feeds()
    {
        string[] expected =
        [
            "https://g1.globo.com/rss/g1/politica/",
            "https://g1.globo.com/rss/g1/economia/",
            "https://g1.globo.com/rss/g1/tecnologia/",
            "https://ge.globo.com/rss/ge/futebol/",
            "https://ge.globo.com/rss/ge/combate/",
        ];

        Assert.Equal(expected, G1SourceModule.Feeds.Select(feed => feed.Url.ToString()));
    }
}
