using ArticleMonitor.Sources.OAntagonista;

namespace ArticleMonitor.Sources.Tests.OAntagonista;

public class OAntagonistaSourceModuleTests
{
    [Fact]
    public void Declares_o_antagonista_in_portuguese_on_its_own_host()
    {
        var definition = OAntagonistaSourceModule.SourceDefinition;

        Assert.Equal("o-antagonista", definition.Key.Value);
        Assert.Equal("O Antagonista", definition.Name);
        Assert.Equal("pt-BR", definition.Language);
        Assert.Equal(["oantagonista.com.br"], definition.AllowedHosts);
    }

    [Fact]
    public void Follows_the_general_feed() =>
        Assert.Equal("https://oantagonista.com.br/feed/", OAntagonistaSourceModule.Feed.Url.ToString());
}
