using ArticleMonitor.Sources.MeioBit;

namespace ArticleMonitor.Sources.Tests.MeioBit;

public class MeioBitSourceModuleTests
{
    [Fact]
    public void Declares_meio_bit_in_portuguese_on_its_own_host()
    {
        var definition = MeioBitSourceModule.SourceDefinition;

        Assert.Equal("meio-bit", definition.Key.Value);
        Assert.Equal("pt-BR", definition.Language);
        Assert.Equal(["meiobit.com"], definition.AllowedHosts);
    }

    [Fact]
    public void Follows_the_general_feed()
    {
        string[] expected =
        [
            "https://meiobit.com/feed/",
        ];

        Assert.Equal(expected, MeioBitSourceModule.Feeds.Select(feed => feed.Url.ToString()));
    }
}
