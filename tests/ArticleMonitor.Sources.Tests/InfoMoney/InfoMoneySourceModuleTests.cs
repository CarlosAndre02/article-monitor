using ArticleMonitor.Sources.InfoMoney;

namespace ArticleMonitor.Sources.Tests.InfoMoney;

public class InfoMoneySourceModuleTests
{
    [Fact]
    public void Declares_infomoney_in_portuguese_on_its_own_host()
    {
        var definition = InfoMoneySourceModule.SourceDefinition;

        Assert.Equal("infomoney", definition.Key.Value);
        Assert.Equal("InfoMoney", definition.Name);
        Assert.Equal("pt-BR", definition.Language);
        Assert.Equal(["www.infomoney.com.br"], definition.AllowedHosts);
    }

    [Fact]
    public void Follows_the_general_feed() =>
        Assert.Equal("https://www.infomoney.com.br/feed/", InfoMoneySourceModule.Feed.Url.ToString());
}
