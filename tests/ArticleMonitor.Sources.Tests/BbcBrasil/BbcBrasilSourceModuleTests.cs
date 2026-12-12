using ArticleMonitor.Sources.BbcBrasil;

namespace ArticleMonitor.Sources.Tests.BbcBrasil;

public class BbcBrasilSourceModuleTests
{
    [Fact]
    public void Declares_bbc_brasil_in_portuguese_on_its_own_host()
    {
        var definition = BbcBrasilSourceModule.SourceDefinition;

        Assert.Equal("bbc-brasil", definition.Key.Value);
        Assert.Equal("pt-BR", definition.Language);
        Assert.Equal(["www.bbc.com"], definition.AllowedHosts);
    }

    [Fact]
    public void Follows_the_general_feed()
    {
        string[] expected =
        [
            "https://feeds.bbci.co.uk/portuguese/rss.xml",
        ];

        Assert.Equal(expected, BbcBrasilSourceModule.Feeds.Select(feed => feed.Url.ToString()));
    }
}
