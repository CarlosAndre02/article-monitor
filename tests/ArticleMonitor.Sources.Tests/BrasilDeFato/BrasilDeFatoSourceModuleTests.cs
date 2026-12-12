using ArticleMonitor.Sources.BrasilDeFato;

namespace ArticleMonitor.Sources.Tests.BrasilDeFato;

public class BrasilDeFatoSourceModuleTests
{
    [Fact]
    public void Declares_brasil_de_fato_in_portuguese_on_its_own_host()
    {
        var definition = BrasilDeFatoSourceModule.SourceDefinition;

        Assert.Equal("brasil-de-fato", definition.Key.Value);
        Assert.Equal("pt-BR", definition.Language);
        Assert.Equal(["www.brasildefato.com.br"], definition.AllowedHosts);
    }

    [Fact]
    public void Follows_the_general_feed()
    {
        string[] expected =
        [
            "https://www.brasildefato.com.br/feed/",
        ];

        Assert.Equal(expected, BrasilDeFatoSourceModule.Feeds.Select(feed => feed.Url.ToString()));
    }
}
