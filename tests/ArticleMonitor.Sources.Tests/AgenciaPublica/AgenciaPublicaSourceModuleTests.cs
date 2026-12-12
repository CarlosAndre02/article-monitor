using ArticleMonitor.Sources.AgenciaPublica;

namespace ArticleMonitor.Sources.Tests.AgenciaPublica;

public class AgenciaPublicaSourceModuleTests
{
    [Fact]
    public void Declares_agencia_publica_in_portuguese_on_its_own_host()
    {
        var definition = AgenciaPublicaSourceModule.SourceDefinition;

        Assert.Equal("agencia-publica", definition.Key.Value);
        Assert.Equal("pt-BR", definition.Language);
        Assert.Equal(["apublica.org"], definition.AllowedHosts);
    }

    [Fact]
    public void Follows_the_general_feed()
    {
        string[] expected =
        [
            "https://apublica.org/feed/",
        ];

        Assert.Equal(expected, AgenciaPublicaSourceModule.Feeds.Select(feed => feed.Url.ToString()));
    }
}
