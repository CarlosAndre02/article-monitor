using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Domain.Keywords;
using Microsoft.Extensions.Logging;

namespace ArticleMonitor.Application.Keywords;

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

    [LoggerMessage(Level = LogLevel.Information, Message = "Keyword {KeywordId} registered: {Keyword}")]
    private static partial void LogRegistered(ILogger logger, int keywordId, string keyword);

    [LoggerMessage(Level = LogLevel.Information, Message = "Keyword {KeywordId} removed")]
    private static partial void LogRemoved(ILogger logger, int keywordId);
}
