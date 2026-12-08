using System.Text.Json;
using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Infrastructure.Llm;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class TermCloudGeneratorTests
{
    private const string ValidAnswer = """
        {
          "terms": [
            { "term": "IPCA", "kind": "Synonym", "weight": 0.9 },
            { "term": "Copom", "kind": "Related", "weight": 0.6 }
          ],
          "negatives": ["inflação cósmica"]
        }
        """;

    private static readonly LlmOptions Options = new() { Model = "qwen3.5:4b", Timeout = TimeSpan.FromMinutes(3) };

    private readonly FakeTimeProvider _clock = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Turns_the_answer_into_candidates_labelled_with_the_model()
    {
        var generated = await Generate(new FakeChatClient((_, _) => Task.FromResult(Text(ValidAnswer))));

        Assert.Equal("ollama/qwen3.5:4b", generated.Model);
        Assert.Equal(
            [
                new TermCandidate("IPCA", TermKind.Synonym, 0.9m),
                new TermCandidate("Copom", TermKind.Related, 0.6m),
                new TermCandidate("inflação cósmica", TermKind.Negative, null),
            ],
            generated.Candidates);
    }

    [Fact]
    public async Task Asks_for_a_json_schema_and_sends_the_keyword_as_data()
    {
        var chat = new FakeChatClient((_, _) => Task.FromResult(Text(ValidAnswer)));

        await Generate(chat, description: "Preços no Brasil");

        Assert.IsType<ChatResponseFormatJson>(chat.Options?.ResponseFormat);
        var user = Assert.Single(chat.Messages, message => message.Role == ChatRole.User);
        Assert.Equal("<palavra>Inflação</palavra>\n<descricao>Preços no Brasil</descricao>", user.Text);
    }

    [Fact]
    public async Task An_answer_without_terms_gives_no_candidates()
    {
        var generated = await Generate(new FakeChatClient((_, _) => Task.FromResult(Text("{}"))));

        Assert.Empty(generated.Candidates);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "terms": [{ "term": "IPCA", "kind": "Unknown", "weight": 1 }] }""")]
    public async Task An_answer_that_is_not_the_schema_is_invalid(string answer)
    {
        var failure = await Assert.ThrowsAsync<TermCloudGenerationException>(
            () => Generate(new FakeChatClient((_, _) => Task.FromResult(Text(answer)))));

        Assert.Equal(GenerationFailure.InvalidResponse, failure.Reason);
    }

    [Fact]
    public async Task A_json_error_from_the_provider_client_is_an_invalid_answer()
    {
        var failure = await Assert.ThrowsAsync<TermCloudGenerationException>(
            () => Generate(new FakeChatClient((_, _) => throw new JsonException("Bad token"))));

        Assert.Equal(GenerationFailure.InvalidResponse, failure.Reason);
    }

    [Fact]
    public async Task An_unreachable_provider_is_unavailable()
    {
        var failure = await Assert.ThrowsAsync<TermCloudGenerationException>(
            () => Generate(new FakeChatClient((_, _) => throw new HttpRequestException("Connection refused"))));

        Assert.Equal(GenerationFailure.ProviderUnavailable, failure.Reason);
    }

    [Fact]
    public async Task No_answer_within_the_timeout_is_a_timeout()
    {
        var chat = new FakeChatClient(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Text(ValidAnswer);
        });

        var generation = Generate(chat);
        _clock.Advance(Options.Timeout);
        var failure = await Assert.ThrowsAsync<TermCloudGenerationException>(() => generation);

        Assert.Equal(GenerationFailure.Timeout, failure.Reason);
    }

    [Fact]
    public async Task A_timeout_of_the_provider_client_is_a_timeout()
    {
        var chat = new FakeChatClient((_, _) => throw new TaskCanceledException("The request timed out."));

        var failure = await Assert.ThrowsAsync<TermCloudGenerationException>(() => Generate(chat));

        Assert.Equal(GenerationFailure.Timeout, failure.Reason);
    }

    [Fact]
    public async Task Stopping_the_caller_is_not_a_failure()
    {
        using var stop = new CancellationTokenSource();
        var chat = new FakeChatClient(async (_, token) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Text(ValidAnswer);
        });

        var generation = new TermCloudGenerator(chat, Microsoft.Extensions.Options.Options.Create(Options), _clock)
            .GenerateAsync(KeywordText.From("Inflação"), description: null, stop.Token);
        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => generation);
    }

    private Task<GeneratedTerms> Generate(FakeChatClient chat, string? description = null)
    {
        KeywordDescription.TryCreate(description, out var parsed);
        return new TermCloudGenerator(chat, Microsoft.Extensions.Options.Options.Create(Options), _clock)
            .GenerateAsync(KeywordText.From("Inflação"), parsed, Ct);
    }

    private static ChatResponse Text(string text) => new(new ChatMessage(ChatRole.Assistant, text));

    private sealed class FakeChatClient(
        Func<IEnumerable<ChatMessage>, CancellationToken, Task<ChatResponse>> respond) : IChatClient
    {
        public List<ChatMessage> Messages { get; } = [];

        public ChatOptions? Options { get; private set; }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Messages.AddRange(messages);
            Options = options;
            return respond(messages, cancellationToken);
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages,
            ChatOptions? options = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}
