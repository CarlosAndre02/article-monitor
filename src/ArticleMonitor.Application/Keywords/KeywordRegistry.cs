using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.Logging;

namespace ArticleMonitor.Application.Keywords;

public enum GenerationRequestResult
{
    Requested,
    NotFound,

    /// <summary>The cloud already exists; generating it again would discard it.</summary>
    AlreadyReady,
}

/// <summary>Registers and removes keywords. Their term clouds are generated later, by the worker.</summary>
public sealed partial class KeywordRegistry(
    IKeywordRepository keywords,
    TimeProvider clock,
    ILogger<KeywordRegistry> logger)
{
    /// <summary>The registered keyword, or null when one with the same comparison key already exists.</summary>
    public async Task<KeywordSummary?> RegisterAsync(
        KeywordText text, KeywordDescription? description, CancellationToken cancellationToken)
    {
        var keyword = Keyword.Register(text, description, clock.GetUtcNow());
        if (await keywords.TryAddAsync(keyword, cancellationToken) == AddKeywordResult.Duplicate) return null;

        LogRegistered(logger, keyword.Id, keyword.Text);
        return KeywordSummary.Of(keyword);
    }

    /// <summary>Removes the keyword and everything derived from it. False when it does not exist.</summary>
    public async Task<bool> RemoveAsync(int id, CancellationToken cancellationToken)
    {
        if (!await keywords.RemoveAsync(id, cancellationToken)) return false;

        LogRemoved(logger, id);
        return true;
    }

    /// <summary>
    /// Makes a pending or failed keyword due right away, with a fresh set of attempts. The worker picks it up at
    /// its next check.
    /// </summary>
    public async Task<GenerationRequestResult> RequestGenerationAsync(int id, CancellationToken cancellationToken)
    {
        var keyword = await keywords.FindAsync(id, cancellationToken);
        if (keyword is null) return GenerationRequestResult.NotFound;
        if (!keyword.TryRequestGeneration(clock.GetUtcNow())) return GenerationRequestResult.AlreadyReady;

        // Stale: removed or just generated meanwhile; either way there is nothing left to request.
        if (await keywords.TrySaveAsync(keyword, cancellationToken) == SaveKeywordResult.Stale)
            return await keywords.FindAsync(id, cancellationToken) is null
                ? GenerationRequestResult.NotFound
                : GenerationRequestResult.AlreadyReady;

        LogGenerationRequested(logger, id);
        return GenerationRequestResult.Requested;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Keyword {KeywordId} registered: {Keyword}")]
    private static partial void LogRegistered(ILogger logger, int keywordId, string keyword);

    [LoggerMessage(Level = LogLevel.Information, Message = "Keyword {KeywordId} removed")]
    private static partial void LogRemoved(ILogger logger, int keywordId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Keyword {KeywordId}: term cloud generation requested")]
    private static partial void LogGenerationRequested(ILogger logger, int keywordId);
}
