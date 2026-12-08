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

    private static LlmOptions Options(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create(setting.Key, (string?)setting.Value))
                .Append(KeyValuePair.Create("Llm:Model", (string?)"some-model")))
            .Build();

        using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLlm()
            .BuildServiceProvider();
        return services.GetRequiredService<IOptions<LlmOptions>>().Value;
    }
}
