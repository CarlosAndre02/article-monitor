using System.Globalization;
using ArticleMonitor.Application.Articles;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;

namespace ArticleMonitor.Worker.Commands;

/// <summary>
/// <c>score keywordId [N]</c>: scores the N articles stored most recently for a ready keyword, with its stored cloud,
/// and prints them from the highest score, with what matched where. Stores nothing: used to calibrate the score.
/// </summary>
internal static class ScoreCommand
{
    public const string Name = "score";
    public const int DefaultCount = 50;
    public const int MaxCount = 500;

    public const int Success = 0;
    public const int KeywordError = 1;
    public const int UsageError = 2;

    private static readonly string Usage =
        $"Usage: {Name} <keywordId> [N]  (N from 1 to {MaxCount}, default {DefaultCount})";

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
        var analyzer = scope.ServiceProvider.GetRequiredService<ITextAnalyzer>();
        Write(output, keyword.Text, Score(analyzer, keyword, articles));
        return Success;
    }

    public static bool TryParse(string[] args, out int keywordId, out int count)
    {
        keywordId = 0;
        count = DefaultCount;
        return args switch
        {
            [Name, var id] => TryParsePositive(id, out keywordId),
            [Name, var id, var raw] => TryParsePositive(id, out keywordId)
                && TryParsePositive(raw, out count) && count <= MaxCount,
            _ => false,
        };
    }

    /// <summary>From the highest score; the terms come from the cloud, the title from the source.</summary>
    public static void Write(
        TextWriter output, string keyword, IReadOnlyList<(CollectedArticle Article, LexicalScore Score)> scored)
    {
        output.WriteLine($"{keyword} · {scored.Count} articles · lexical score v{LexicalScorer.Version}");
        foreach (var (article, score) in scored.OrderByDescending(item => item.Score.Value))
        {
            var stored = score.IsStored ? string.Empty : "  (not stored)";
            output.WriteLine($"{Percent(score.Value),4}  #{article.Id} · {TerminalText.Safe(article.Title)}{stored}");
            if (score.Matches.Count > 0) output.WriteLine($"      {Explain(score.Matches)}");
            output.WriteLine($"      {article.Url}");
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

    private static List<(CollectedArticle Article, LexicalScore Score)> Score(
        ITextAnalyzer analyzer, Keyword keyword, IReadOnlyList<CollectedArticle> articles)
    {
        var clouds = articles
            .Select(article => article.Language)
            .Distinct()
            .ToDictionary(language => language, language => analyzer.AnalyzeCloud(keyword, language));

        return
        [
            .. articles.Select(article => (article, LexicalScorer.Score(
                analyzer.AnalyzeArticle(article.Title, article.Lead, article.Content, article.Language),
                clouds[article.Language]))),
        ];
    }

    private static bool TryParsePositive(string raw, out int value) =>
        int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

    private static string Percent(decimal value) =>
        (value * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
}
