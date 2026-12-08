using ArticleMonitor.Infrastructure.Llm;
using Microsoft.Extensions.AI;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class LlmProviderDefaultsTests
{
    [Fact]
    public void A_local_model_runs_without_thinking_and_at_a_low_temperature()
    {
        var chat = Defaults(LlmProvider.Ollama);

        Assert.Equal(ReasoningEffort.None, chat.Reasoning?.Effort);
        Assert.Equal(0.2f, chat.Temperature);
    }

    [Fact]
    public void Claude_keeps_its_own_temperature()
    {
        var chat = Defaults(LlmProvider.Anthropic);

        Assert.Equal(ReasoningEffort.Low, chat.Reasoning?.Effort);
        Assert.Null(chat.Temperature);
    }

    [Theory]
    [InlineData(LlmProvider.Ollama)]
    [InlineData(LlmProvider.Anthropic)]
    public void A_setting_of_the_call_wins(LlmProvider provider)
    {
        var chat = new ChatOptions
        {
            Temperature = 0.7f,
            Reasoning = new ReasoningOptions { Effort = ReasoningEffort.High },
        };

        LlmDependencyInjection.ApplyProviderDefaults(chat, provider);

        Assert.Equal((0.7f, ReasoningEffort.High), (chat.Temperature, chat.Reasoning.Effort));
    }

    private static ChatOptions Defaults(LlmProvider provider)
    {
        var chat = new ChatOptions();
        LlmDependencyInjection.ApplyProviderDefaults(chat, provider);
        return chat;
    }
}
