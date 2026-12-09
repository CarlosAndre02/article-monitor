using ArticleMonitor.Application.Articles;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.UnitTests.Application;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Infrastructure.Text;
using ArticleMonitor.Worker.Commands;

namespace ArticleMonitor.UnitTests.Worker.Commands;

public class ScoreCommandTests
{
    [Fact]
    public void Scores_the_default_count_without_a_number()
    {
        Assert.True(ScoreCommand.TryParse(["score", "7"], out var keywordId, out var count));
        Assert.Equal((7, ScoreCommand.DefaultCount), (keywordId, count));
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("500", 500)]
    public void Accepts_a_count_within_the_limit(string raw, int expected)
    {
        Assert.True(ScoreCommand.TryParse(["score", "7", raw], out _, out var count));
        Assert.Equal(expected, count);
    }

    [Fact]
    public void Leaves_the_configuration_switches_to_the_host()
    {
        Assert.True(ScoreCommand.TryParse(
            ["score", "--Relevance:LexicalWeight=0.7", "7", "20", "--Relevance:SimilarityLow=0.1"],
            out var keywordId,
            out var count));
        Assert.Equal((7, 20), (keywordId, count));
    }

    [Theory]
    [InlineData("score")]
    [InlineData("score", "0")]
    [InlineData("score", "-1")]
    [InlineData("score", "inflação")]
    [InlineData("score", "7", "0")]
    [InlineData("score", "7", "501")]
    [InlineData("score", "7", "5", "6")]
    public void Rejects_any_other_arguments(params string[] args) =>
        Assert.False(ScoreCommand.TryParse(args, out _, out _));

    [Fact]
    public void Explains_where_each_term_appeared() =>
        Assert.Equal(
            "title: IPCA · lead: juros · body: IPCA (3×), Copom (2×)",
            ScoreCommand.Explain(
                [new TermMatch("IPCA", 1, 0, 3), new TermMatch("juros", 0, 1, 0), new TermMatch("Copom", 0, 0, 2)]));

    [Fact]
    public void Prints_the_articles_from_the_highest_relevance_with_its_parts_and_marks_the_ones_not_stored()
    {
        var output = Print(
            Article(1, "Time vence o clássico", "Leia também: economia cresce."),
            Article(2, "IPCA sobe em novembro"));

        Assert.Contains(
            $"Inflação · 2 articles · rule v{Rule.Version} · fake/embedder@256 · lexical weight 0.5, similarity "
            + "0.12 to 0.5\n",
            output,
            StringComparison.Ordinal);
        Assert.True(
            output.IndexOf("#2 ·", StringComparison.Ordinal) < output.IndexOf("#1 ·", StringComparison.Ordinal),
            output);
        Assert.Contains(
            " 86%  #2 · IPCA sobe em novembro\n      lexical 72% · semantic 100% · title: IPCA\n",
            output,
            StringComparison.Ordinal);
        Assert.Contains(
            "  3%  #1 · Time vence o clássico  (not stored)\n      lexical 3% · body: economia\n",
            output,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Never_prints_terminal_escapes_or_bidi_controls_from_the_source()
    {
        var output = Print(Article(1, "IPCA\u001b[2J sobe‮"));

        Assert.Contains("IPCA[2J sobe", output, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', output);
        Assert.DoesNotContain('‮', output);
    }

    private static string Print(params CollectedArticle[] articles)
    {
        using var analyzer = new LuceneTextAnalyzer();
        var keyword = Keyword.Register(KeywordText.From("Inflação"), null, DateTimeOffset.UnixEpoch);
        keyword.TryBeginAttempt(DateTimeOffset.UnixEpoch);
        Assert.True(TermCloud.TryCreate(
            keyword.ToText(), [new("IPCA", TermKind.Synonym, 0.9m), new("economia", TermKind.Generic, 0.1m)],
            out var cloud));
        keyword.CompleteGeneration(cloud, "fake/model", DateTimeOffset.UnixEpoch);

        // Every article a full semantic match: only the lexical score tells them apart.
        var scored = articles
            .Select(article =>
            {
                var lexical = LexicalScorer.Score(
                    analyzer.AnalyzeArticle(article.Title, article.Lead, article.Content, article.Language),
                    analyzer.AnalyzeCloud(keyword, article.Language));
                var relevance = lexical.IsStored
                    ? RelevanceScorer.Compose(lexical, Rule.Weights.SimilarityHigh, Rule.Weights)
                    : null;
                return new ScoredArticle(article, lexical, relevance);
            })
            .ToList();

        using var output = new StringWriter { NewLine = "\n" };
        ScoreCommand.Write(output, keyword.Text, Rule, scored);
        return output.ToString();
    }

    private static ScoringRule Rule { get; } =
        new(Microsoft.Extensions.Options.Options.Create(new RelevanceOptions()), new FakeTextEmbedder());

    private static CollectedArticle Article(long id, string title, string? content = null) =>
        new(
            id,
            "g1",
            $"https://g1.globo.com/a{id}",
            "pt-BR",
            title,
            Lead: null,
            PublishedAt: null,
            CollectedAt: DateTimeOffset.UnixEpoch,
            content is null ? ContentStatus.LeadOnly : ContentStatus.Full,
            content);
}
