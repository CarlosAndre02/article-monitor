using ArticleMonitor.Sources.ManualDoUsuario;

namespace ArticleMonitor.Sources.Tests.ManualDoUsuario;

public class ManualDoUsuarioSourceModuleTests
{
    [Fact]
    public void Declares_manual_do_usuario_in_portuguese_on_its_own_host()
    {
        var definition = ManualDoUsuarioSourceModule.SourceDefinition;

        Assert.Equal("manual-do-usuario", definition.Key.Value);
        Assert.Equal("pt-BR", definition.Language);
        Assert.Equal(["manualdousuario.net"], definition.AllowedHosts);
    }

    [Fact]
    public void Follows_the_general_feed()
    {
        string[] expected =
        [
            "https://manualdousuario.net/feed/",
        ];

        Assert.Equal(expected, ManualDoUsuarioSourceModule.Feeds.Select(feed => feed.Url.ToString()));
    }
}
