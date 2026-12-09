using System.Globalization;
using ArticleMonitor.Application.Articles;
using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Worker.Commands;

/// <summary>
/// <c>score keywordId [N]</c>: scores the N articles stored most recently for a ready keyword, with its stored cloud
/// and embeddings made on the spot, and prints them from the highest relevance, with its parts and what matched
/// where. Stores nothing: used to calibrate the score, also with other <c>Relevance</c> settings given as arguments.
/// </summary>
internal static class ScoreCommand
{
    public const string Name = "score";
    public const int DefaultCount = 50;
    public const int MaxCount = 500;

    public const int Success = 0;
    public const int KeywordError = 1;
    public const int UsageError = 2;
    public const int EmbeddingError = 3;

    private const int EmbeddingBatchSize = 32;

    // Configuration switches (--Relevance:LexicalWeight=...) go to the host, not to the command.
    private const string SwitchPrefix = "--";

    private static readonly string Usage =
        $"Usage: {Name} <keywordId> [N] [--Relevance:LexicalWeight=<0-1>] [--Relevance:SimilarityLow=<-1-1>] "
        + $"[--Relevance:SimilarityHigh=<-1-1>]  (N from 1 to {MaxCount}, default {DefaultCount})";

    private static readonly (string Label, Func<TermMatch, int> Count)[] Fields =
    [
        ("title", match => match.Title),
        ("lead", match => match.Lead),
        ("body", match => match.Body),
    ];

    public static bool IsInvoked(string[] args) => args is [Name, ..];

    public static async Task<int> RunAsync(
        IServiceProvider services, string[] args, TextWriter output, TextWriter error)
    {
        if (!TryParse(args, out var keywordId, out var count))
        {
            await error.WriteLineAsync(Usage);
            return UsageError;
        }

        await using var scope = services.CreateAsyncScope();
        var keyword = await scope.ServiceProvider.GetRequiredService<IKeywordRepository>()
            .FindAsync(keywordId, CancellationToken.None);
        if (keyword is not { Status: KeywordStatus.Ready })
        {
            await error.WriteLineAsync($"Keyword {keywordId} does not exist or has no term cloud yet.");
            return KeywordError;
        }

        var articles = await scope.ServiceProvider.GetRequiredService<IArticleQueries>()
            .ListLatestAsync(count, CancellationToken.None);
        var rule = scope.ServiceProvider.GetRequiredService<ScoringRule>();
        try
        {
            var scored = await ScoreAsync(
                scope.ServiceProvider.GetRequiredService<ITextAnalyzer>(),
                scope.ServiceProvider.GetRequiredService<ITextEmbedder>(),
                rule,
                keyword,
                articles);
            Write(output, keyword.Text, rule, scored);
            return Success;
        }
        catch (EmbeddingException exception)
        {
            await error.WriteLineAsync($"The embedding model failed ({exception.Reason}): {exception.Message}");
            return EmbeddingError;
        }
    }

    public static bool TryParse(string[] args, out int keywordId, out int count)
    {
        keywordId = 0;
        count = DefaultCount;
        return args.Where(arg => !arg.StartsWith(SwitchPrefix, StringComparison.Ordinal)).ToArray() switch
        {
            [Name, var id] => TryParsePositive(id, out keywordId),
            [Name, var id, var raw] => TryParsePositive(id, out keywordId)
                && TryParsePositive(raw, out count) && count <= MaxCount,
            _ => false,
        };
    }

    /// <summary>From the highest relevance; the terms come from the cloud, the title from the source.</summary>
    public static void Write(TextWriter output, string keyword, ScoringRule rule, IReadOnlyList<ScoredArticle> scored)
    {
        output.WriteLine(
            $"{keyword} · {scored.Count} articles · rule v{rule.Version} · {rule.EmbeddingModel} · "
            + $"lexical weight {rule.Weights.LexicalWeight.ToString(CultureInfo.InvariantCulture)}, similarity "
            + $"{rule.Weights.SimilarityLow.ToString(CultureInfo.InvariantCulture)} to "
            + $"{rule.Weights.SimilarityHigh.ToString(CultureInfo.InvariantCulture)}");
        foreach (var item in scored.OrderByDescending(item => item.Value))
        {
            var stored = item.Relevance is null ? "  (not stored)" : string.Empty;
            var title = TerminalText.Safe(item.Article.Title);
            output.WriteLine($"{Percent(item.Value),4}  #{item.Article.Id} · {title}{stored}");
            output.WriteLine($"      {Detail(item)}");
            output.WriteLine($"      {item.Article.Url}");
        }
    }

    /// <summary>Where each term appeared, e.g. "title: IPCA · lead: juros · body: IPCA (3×), Copom (2×)".</summary>
    public static string Explain(IReadOnlyList<TermMatch> matches) =>
        string.Join(" · ", Fields
            .Select(field => (field.Label, Terms: matches
                .Where(match => field.Count(match) > 0)
                .Select(match => field.Count(match) > 1 ? $"{match.Term} ({field.Count(match)}×)" : match.Term)
                .ToList()))
            .Where(field => field.Terms.Count > 0)
            .Select(field => $"{field.Label}: {string.Join(", ", field.Terms)}"));

    /// <summary>E.g. "lexical 60% · semantic 82% · title: IPCA"; a pair not stored has no semantic part.</summary>
    private static string Detail(ScoredArticle item)
    {
        IEnumerable<string> parts =
        [
            $"lexical {Percent(item.Lexical.Value)}",
            .. item.Relevance is { } relevance ? [$"semantic {Percent(relevance.Semantic)}"] : Array.Empty<string>(),
            .. item.Lexical.Matches.Count > 0 ? [Explain(item.Lexical.Matches)] : Array.Empty<string>(),
        ];
        return string.Join(" · ", parts);
    }

    private static async Task<IReadOnlyList<ScoredArticle>> ScoreAsync(
        ITextAnalyzer analyzer,
        ITextEmbedder embedder,
        ScoringRule rule,
        Keyword keyword,
        IReadOnlyList<CollectedArticle> articles)
    {
        var query = await embedder.EmbedQueryAsync(EmbeddingQuery.For(keyword), CancellationToken.None);
        var embeddings = new List<Embedding>();
        foreach (var batch in articles.Chunk(EmbeddingBatchSize))
        {
            embeddings.AddRange(await embedder.EmbedArticlesAsync(
                [.. batch.Select(article => new ArticleText(article.Title, article.Lead))], CancellationToken.None));
        }

        var clouds = articles
            .Select(article => article.Language)
            .Distinct()
            .ToDictionary(language => language, language => analyzer.AnalyzeCloud(keyword, language));

        return
        [
            .. articles.Zip(embeddings, (article, embedding) =>
            {
                var lexical = LexicalScorer.Score(
                    analyzer.AnalyzeArticle(article.Title, article.Lead, article.Content, article.Language),
                    clouds[article.Language]);
                var relevance = lexical.IsStored
                    ? RelevanceScorer.Compose(lexical, embedding.Similarity(query), rule.Weights)
                    : null;
                return new ScoredArticle(article, lexical, relevance);
            }),
        ];
    }

    private static bool TryParsePositive(string raw, out int value) =>
        int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

    private static string Percent(decimal value) =>
        (value * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
}

/// <summary>An article's scores for the keyword; no relevance when the lexical score is below what is stored.</summary>
internal sealed record ScoredArticle(CollectedArticle Article, LexicalScore Lexical, RelevanceScore? Relevance)
{
    public decimal Value => Relevance?.Value ?? Lexical.Value;
}
