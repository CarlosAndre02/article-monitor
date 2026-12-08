using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Infrastructure.Llm;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class LlmOptionsTests
{
    private const string Key = "sk-ant-test";

    [Fact]
    public void Claude_takes_the_key_from_the_root_of_the_configuration()
    {
        var options = Options(("Llm:Provider", "Anthropic"), ("ANTHROPIC_API_KEY", Key));

        Assert.Equal(Key, options.AnthropicApiKey);
    }

    [Fact]
    public void Claude_without_a_key_does_not_start()
    {
        var error = Assert.Throws<OptionsValidationException>(() => Options(("Llm:Provider", "Anthropic")));

        Assert.Contains("ANTHROPIC_API_KEY", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_key_in_the_llm_section_is_ignored()
    {
        Assert.Throws<OptionsValidationException>(
            () => Options(("Llm:Provider", "Anthropic"), ("Llm:AnthropicApiKey", Key)));
    }

    [Fact]
    public void A_local_model_needs_no_key()
    {
        var options = Options(("Llm:Provider", "Ollama"));

        Assert.Null(options.AnthropicApiKey);
    }

    [Fact]
    public void No_model_does_not_start()
    {
        using var services = Services(("Llm:Provider", "Ollama"));

        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<LlmOptions>>().Value);
    }

    [Theory]
    [InlineData("Ollama")]
    [InlineData("Anthropic")]
    public void Each_provider_backs_the_term_cloud_generator(string provider)
    {
        using var services = Services(
            ("Llm:Provider", provider), ("Llm:Model", "some-model"), ("ANTHROPIC_API_KEY", Key));

        Assert.IsType<TermCloudGenerator>(services.GetRequiredService<ITermCloudGenerator>());
    }

    private static LlmOptions Options(params (string Key, string Value)[] settings)
    {
        using var services = Services([.. settings, ("Llm:Model", "some-model")]);
        return services.GetRequiredService<IOptions<LlmOptions>>().Value;
    }

    private static ServiceProvider Services(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create(setting.Key, (string?)setting.Value)))
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddLlm()
            .BuildServiceProvider();
    }
}
