using ArticleMonitor.Application.Keywords;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Worker.Commands;

namespace ArticleMonitor.UnitTests.Worker.Commands;

public class CloudCommandTests
{
    [Fact]
    public void Takes_the_keyword_and_an_optional_description()
    {
        Assert.True(CloudCommand.TryParse(["cloud", "Inflação"], out var keyword, out var description));
        Assert.Equal("Inflação", keyword.Value);
        Assert.Null(description);

        Assert.True(CloudCommand.TryParse(["cloud", "IA", "Inteligência artificial"], out _, out description));
        Assert.Equal("Inteligência artificial", description?.Value);
    }

    [Fact]
    public void Leaves_configuration_switches_to_the_host()
    {
        Assert.True(CloudCommand.TryParse(
            ["cloud", "--Llm:Model=gemma3:4b", "Inflação", "--Llm:Provider=Ollama"], out var keyword, out _));
        Assert.Equal("Inflação", keyword.Value);
    }

    public static TheoryData<string[]> InvalidArguments =>
        new(["cloud"], ["cloud", " - "], ["cloud", "a", "b", "c"]);

    [Theory]
    [MemberData(nameof(InvalidArguments))]
    public void Rejects_a_missing_or_invalid_keyword_and_extra_arguments(string[] args) =>
        Assert.False(CloudCommand.TryParse(args, out _, out _));

    [Fact]
    public void Prints_each_term_and_whether_the_cloud_is_valid()
    {
        var output = new StringWriter();
        var generated = new GeneratedTerms(
            [new("IPCA", TermKind.Synonym, 0.9m), new("Big \u001b[2JBang", TermKind.Negative, null)],
            "ollama/qwen3.5:4b");

        CloudCommand.Write(output, KeywordText.From("Inflação"), generated, TimeSpan.FromSeconds(7.25));

        var text = output.ToString();
        Assert.Contains("Inflação · ollama/qwen3.5:4b · 7.3 s", text, StringComparison.Ordinal);
        Assert.Contains("Synonym   0.90  IPCA", text, StringComparison.Ordinal);
        Assert.Contains("Big [2JBang", text, StringComparison.Ordinal);
        Assert.Contains("Valid cloud: 2 terms.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Says_when_the_cloud_is_invalid()
    {
        var output = new StringWriter();
        var generated = new GeneratedTerms([new("IPCA", TermKind.Synonym, 2m)], "ollama/qwen3.5:4b");

        CloudCommand.Write(output, KeywordText.From("Inflação"), generated, TimeSpan.Zero);

        Assert.Contains("Invalid cloud", output.ToString(), StringComparison.Ordinal);
    }
}
