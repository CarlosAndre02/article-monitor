using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Infrastructure.Llm;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ArticleMonitor.LiveTests;

/// <summary>
/// The term cloud generator against a real LLM: Claude Haiku 5.5 by default, as in the worker, or what
/// <c>Llm__Provider</c> and <c>Llm__Model</c> name. Catches what the fake chat client cannot: a provider ignoring the JSON schema, or an
/// adapter sending the options in a shape the API refuses.
/// </summary>
public sealed class TermCloudLiveTests
{
    // The Worker's, so the tests find the ANTHROPIC_API_KEY the worker uses.
    private const string WorkerUserSecretsId = "ca8fc6ed-41ef-406c-aa5d-a069f6ee611c";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory(Explicit = true)]
    [InlineData("Inflação", "Preços ao consumidor e política monetária no Brasil")]
    [InlineData("IA", "Inteligência artificial, não o verbo ir")]
    public async Task The_answer_is_a_valid_cloud(string keyword, string description)
    {
        await using var services = CreateServices();
        var generator = services.GetRequiredService<ITermCloudGenerator>();
        var text = KeywordText.From(keyword);

        var generated = await generator.GenerateAsync(text, KeywordDescription.From(description), Ct);

        Assert.True(
            TermCloud.TryCreate(text, generated.Candidates, out _),
            $"Invalid cloud from {generated.Model}: "
            + string.Join(", ", generated.Candidates.Select(term => $"{term.Term} ({term.Kind} {term.Weight})")));
    }

    private static ServiceProvider CreateServices()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Llm:Provider"] = "Anthropic",
                ["Llm:Model"] = "claude-haiku-5-5",
            })
            .AddUserSecrets(WorkerUserSecretsId)
            .AddEnvironmentVariables()
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddLlm()
            .BuildServiceProvider();
    }
}
