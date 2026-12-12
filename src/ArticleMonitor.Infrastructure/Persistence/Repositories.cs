using ArticleMonitor.Application.Channels;
using ArticleMonitor.Application.Embeddings;
using ArticleMonitor.Application.Persistence;
using ArticleMonitor.Application.Retention;
using ArticleMonitor.Application.Scoring;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Channels;
using ArticleMonitor.Domain.Collection;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using ArticleMonitor.Domain.Sources;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ArticleMonitor.Infrastructure.Persistence;

internal sealed class SourceRepository(ArticleMonitorDbContext db) : ISourceRepository
{
    // A handful of rows: tracked, so a rename at startup is saved.
    public async Task<IReadOnlyList<Source>> ListAsync(CancellationToken cancellationToken) =>
        await db.Sources.ToListAsync(cancellationToken);

    public async Task<Source?> FindAsync(int id, CancellationToken cancellationToken) =>
        await db.Sources.FindAsync([id], cancellationToken);

    public void Add(Source source) => db.Sources.Add(source);
}

internal sealed class CollectionRunRepository(ArticleMonitorDbContext db) : ICollectionRunRepository
{
    public void Add(CollectionRun run) => db.CollectionRuns.Add(run);

    public async Task<IReadOnlyList<CollectionRun>> ListRunningAsync(CancellationToken cancellationToken) =>
        await db.CollectionRuns.Where(run => run.Status == RunStatus.Running).ToListAsync(cancellationToken);
}

internal sealed class ArticleRepository(ArticleMonitorDbContext db) : IArticleRepository
{
    public async Task<IReadOnlySet<UrlHash>> FindExistingAsync(
        IReadOnlyCollection<UrlHash> hashes, CancellationToken cancellationToken)
    {
        if (hashes.Count == 0) return new HashSet<UrlHash>();

        var existing = await db.Articles.AsNoTracking()
            .Where(article => hashes.Contains(article.UrlHash))
            .Select(article => article.UrlHash)
            .ToListAsync(cancellationToken);

        return existing.ToHashSet();
    }

    public async Task<AddArticleResult> TryAddAsync(Article article, CancellationToken cancellationToken)
    {
        db.Articles.Add(article);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return AddArticleResult.Added;
        }
        catch (DbUpdateException exception) when (SqlServerErrors.IsUniqueViolation(exception))
        {
            // Other pending changes (e.g. run counters) stay tracked and are saved on the next call.
            db.Entry(article).State = EntityState.Detached;
            return AddArticleResult.Duplicate;
        }
    }
}

internal sealed class KeywordRepository(ArticleMonitorDbContext db) : IKeywordRepository
{
    public async Task<AddKeywordResult> TryAddAsync(Keyword keyword, CancellationToken cancellationToken)
    {
        // Checked first because a unique violation is logged by EF Core as an error; the catch covers the race.
        var exists = await db.Keywords.AnyAsync(
            existing => existing.ComparisonKey == keyword.ComparisonKey, cancellationToken);
        if (exists) return AddKeywordResult.Duplicate;

        db.Keywords.Add(keyword);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return AddKeywordResult.Added;
        }
        catch (DbUpdateException exception) when (SqlServerErrors.IsUniqueViolation(exception))
        {
            db.Entry(keyword).State = EntityState.Detached;
            return AddKeywordResult.Duplicate;
        }
    }

    // The derived rows go with it through ON DELETE CASCADE (see KeywordConfiguration).
    public async Task<bool> RemoveAsync(int id, CancellationToken cancellationToken) =>
        await db.Keywords.Where(keyword => keyword.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task<Keyword?> FindAsync(int id, CancellationToken cancellationToken) =>
        await db.Keywords.SingleOrDefaultAsync(keyword => keyword.Id == id, cancellationToken);

    public async Task<Keyword?> FindNextDueAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Keywords
            .Where(keyword => keyword.Status == KeywordStatus.Pending && keyword.NextAttemptAt <= now)
            .OrderBy(keyword => keyword.NextAttemptAt)
            .ThenBy(keyword => keyword.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<SaveKeywordResult> TrySaveAsync(Keyword keyword, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return SaveKeywordResult.Saved;
        }
        // The row version no longer matches, or the row is gone: its new terms then break the foreign key.
        catch (DbUpdateException exception)
            when (exception is DbUpdateConcurrencyException || SqlServerErrors.IsConstraintViolation(exception))
        {
            Detach(keyword);
            return SaveKeywordResult.Stale;
        }
    }

    // A later read then gets the database's state, not the one that failed to save.
    private void Detach(Keyword keyword)
    {
        var entries = db.ChangeTracker.Entries()
            .Where(entry => ReferenceEquals(entry.Entity, keyword) || entry.Entity is KeywordTerm)
            .ToList();
        foreach (var entry in entries) entry.State = EntityState.Detached;
    }
}

internal sealed class KeywordChannelRepository(ArticleMonitorDbContext db) : IKeywordChannelRepository
{
    public async Task<KeywordChannel?> FindAsync(int keywordId, CancellationToken cancellationToken) =>
        await db.KeywordChannels.SingleOrDefaultAsync(channel => channel.KeywordId == keywordId, cancellationToken);

    public async Task<AddChannelResult> TryAddAsync(KeywordChannel channel, CancellationToken cancellationToken)
    {
        db.KeywordChannels.Add(channel);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return AddChannelResult.Added;
        }
        catch (DbUpdateException exception)
            when (SqlServerErrors.IsUniqueViolation(exception) || SqlServerErrors.IsConstraintViolation(exception))
        {
            db.Entry(channel).State = EntityState.Detached;
            return SqlServerErrors.IsUniqueViolation(exception)
                ? AddChannelResult.Duplicate
                : AddChannelResult.KeywordNotFound;
        }
    }

    public async Task<SaveKeywordResult> TrySaveAsync(KeywordChannel channel, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return SaveKeywordResult.Saved;
        }
        // The row version no longer matches, or the row is gone.
        catch (DbUpdateConcurrencyException)
        {
            db.Entry(channel).State = EntityState.Detached;
            return SaveKeywordResult.Stale;
        }
    }

    public async Task<bool> RemoveAsync(int keywordId, CancellationToken cancellationToken) =>
        await db.KeywordChannels
            .Where(channel => channel.KeywordId == keywordId)
            .ExecuteDeleteAsync(cancellationToken) > 0;

    // The last row of the clustered key.
    public async Task<long> NewestArticleIdAsync(CancellationToken cancellationToken) =>
        await db.Articles.MaxAsync(article => (long?)article.Id, cancellationToken) ?? 0;

    public async Task<IReadOnlyList<ActiveChannel>> ListActiveAsync(CancellationToken cancellationToken)
    {
        var rows = await db.KeywordChannels.AsNoTracking()
            .Where(channel => channel.PausedAt == null)
            .Join(db.Keywords, channel => channel.KeywordId, keyword => keyword.Id, (channel, keyword) => new
            {
                Channel = channel,
                keyword.Text,
                keyword.ScoredThroughArticleId,
            })
            .OrderBy(row => row.Channel.KeywordId)
            .ToListAsync(cancellationToken);

        return [.. rows.Select(row => new ActiveChannel(row.Channel, row.Text, row.ScoredThroughArticleId))];
    }
}

internal sealed class ScoreRepository(ArticleMonitorDbContext db) : IScoreRepository
{
    public async Task<IReadOnlyList<Keyword>> ListReadyKeywordsAsync(CancellationToken cancellationToken) =>
        await db.Keywords
            .Where(keyword => keyword.Status == KeywordStatus.Ready)
            .OrderBy(keyword => keyword.Id)
            .ToListAsync(cancellationToken);

    // Seeks the clustered key: a batch costs the same at any depth.
    public async Task<IReadOnlyList<ArticleToScore>> ListArticlesAsync(
        long afterId,
        int count,
        string embeddingModel,
        CancellationToken cancellationToken) =>
        await db.Articles.AsNoTracking()
            .Where(article => article.Id > afterId && article.ContentStatus != ContentStatus.Expired)
            .OrderBy(article => article.Id)
            .Take(count)
            .Select(article => new ArticleToScore(
                article.Id,
                article.Title,
                article.Lead,
                article.Content,
                article.Language,
                article.CollectedAt,
                db.ArticleEmbeddings
                    .Where(embedding => embedding.ArticleId == article.Id && embedding.Model == embeddingModel)
                    .Select(embedding => embedding.Vector)
                    .FirstOrDefault()))
            .ToListAsync(cancellationToken);

    public async Task<SaveKeywordResult> TrySaveAsync(
        IReadOnlyCollection<ArticleKeywordScore> scores, CancellationToken cancellationToken)
    {
        db.ArticleKeywordScores.AddRange(scores);
        return await TrySaveChangesAsync(acceptAllChanges: true, cancellationToken);
    }

    public Task<SaveKeywordResult> TryRestartAsync(Keyword keyword, CancellationToken cancellationToken) =>
        // A transaction of our own must run inside the retry strategy, and accept the changes only once committed.
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.ArticleKeywordScores
                .Where(score => score.KeywordId == keyword.Id)
                .ExecuteDeleteAsync(cancellationToken);

            if (await TrySaveChangesAsync(acceptAllChanges: false, cancellationToken) == SaveKeywordResult.Stale)
                return SaveKeywordResult.Stale;

            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.AcceptAllChanges();
            return SaveKeywordResult.Saved;
        });

    // The row version of a keyword no longer matches, or a keyword or an article is gone: a new score then breaks
    // its foreign key. The next read gets the database's state, not the one that failed to save.
    private async Task<SaveKeywordResult> TrySaveChangesAsync(
        bool acceptAllChanges, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(acceptAllChanges, cancellationToken);
            return SaveKeywordResult.Saved;
        }
        catch (DbUpdateException exception)
            when (exception is DbUpdateConcurrencyException || SqlServerErrors.IsConstraintViolation(exception))
        {
            db.ChangeTracker.Clear();
            return SaveKeywordResult.Stale;
        }
    }
}

internal sealed class EmbeddingRepository(ArticleMonitorDbContext db) : IEmbeddingRepository
{
    public async Task<IReadOnlyList<Keyword>> ListKeywordsToEmbedAsync(
        string model, CancellationToken cancellationToken) =>
        await db.Keywords
            .Where(keyword => keyword.Status == KeywordStatus.Ready && keyword.EmbeddingModel != model)
            .OrderBy(keyword => keyword.Id)
            .ToListAsync(cancellationToken);

    // Two seeks: the last embedded id on the (Model, ArticleId) index, then the clustered key of the articles.
    public async Task<IReadOnlyList<ArticleToEmbed>> ListArticlesToEmbedAsync(
        string model, int count, CancellationToken cancellationToken)
    {
        var lastEmbedded = await db.ArticleEmbeddings
            .Where(embedding => embedding.Model == model)
            .MaxAsync(embedding => (long?)embedding.ArticleId, cancellationToken) ?? 0;

        return await db.Articles.AsNoTracking()
            .Where(article => article.Id > lastEmbedded && article.ContentStatus != ContentStatus.Expired)
            .OrderBy(article => article.Id)
            .Take(count)
            .Select(article => new ArticleToEmbed(article.Id, article.Title, article.Lead, article.CollectedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<SaveKeywordResult> TrySaveKeywordAsync(Keyword keyword, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return SaveKeywordResult.Saved;
        }
        // The row version no longer matches, or the row is gone.
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return SaveKeywordResult.Stale;
        }
    }

    public Task<SaveKeywordResult> TrySaveArticlesAsync(
        IReadOnlyCollection<ArticleEmbedding> embeddings, CancellationToken cancellationToken) =>
        // A transaction of our own must run inside the retry strategy, and accept the changes only once committed.
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            var articleIds = embeddings.Select(embedding => embedding.ArticleId).ToList();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // An embedding of another model is replaced.
            await db.ArticleEmbeddings
                .Where(embedding => articleIds.Contains(embedding.ArticleId))
                .ExecuteDeleteAsync(cancellationToken);
            db.ArticleEmbeddings.AddRange(embeddings);
            try
            {
                await db.SaveChangesAsync(acceptAllChangesOnSuccess: false, cancellationToken);
            }
            // An article is gone: its embedding breaks the foreign key, and the transaction rolls back.
            catch (DbUpdateException exception) when (SqlServerErrors.IsConstraintViolation(exception))
            {
                db.ChangeTracker.Clear();
                return SaveKeywordResult.Stale;
            }

            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.AcceptAllChanges();
            return SaveKeywordResult.Saved;
        });
}

internal sealed class RetentionRepository(ArticleMonitorDbContext db) : IRetentionRepository
{
    public Task<int> ExpireAsync(ExpiryCriteria criteria, int count, CancellationToken cancellationToken) =>
        // A transaction of our own must run inside the retry strategy.
        db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            // A seek on the (ContentStatus, CollectedAt) index; the relevance on the scores' ArticleId index.
            var ids = await db.Articles
                .Where(article => article.ContentStatus != ContentStatus.Expired
                    && article.Id <= criteria.ThroughArticleId)
                .Where(article => article.CollectedAt < criteria.RelevantContentCutoff
                    || (article.CollectedAt < criteria.ContentCutoff
                        && !db.ArticleKeywordScores.Any(score =>
                            score.ArticleId == article.Id && score.Relevance >= criteria.MinRelevance)))
                .OrderBy(article => article.Id)
                .Take(count)
                .Select(article => article.Id)
                .ToListAsync(cancellationToken);
            if (ids.Count == 0) return 0;

            await db.ArticleEmbeddings
                .Where(embedding => ids.Contains(embedding.ArticleId))
                .ExecuteDeleteAsync(cancellationToken);
            await db.Articles
                .Where(article => ids.Contains(article.Id))
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(article => article.Content, (string?)null)
                        .SetProperty(article => article.ContentStatus, ContentStatus.Expired),
                    cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return ids.Count;
        });

    // The scores and the embedding go with the article through ON DELETE CASCADE.
    public async Task<int> DeleteExpiredAsync(
        DateTimeOffset collectedBefore, int count, CancellationToken cancellationToken) =>
        await db.Articles
            .Where(article => article.ContentStatus == ContentStatus.Expired && article.CollectedAt < collectedBefore)
            .OrderBy(article => article.Id)
            .Take(count)
            .ExecuteDeleteAsync(cancellationToken);

    // New articles go to the end of the clustered key, so the room an expired text leaves in an older page is only
    // reused once the pages are compacted. REORGANIZE runs online and can be stopped without losing what it did.
    public async Task CompactAsync(CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            "ALTER INDEX [PK_Articles] ON [Articles] REORGANIZE WITH (LOB_COMPACTION = ON)", cancellationToken);
}

internal static class SqlServerErrors
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;
    private const int ConstraintViolation = 547;

    public static bool IsUniqueViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation };

    /// <summary>A foreign key or CHECK constraint refused the row.</summary>
    public static bool IsConstraintViolation(DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: ConstraintViolation };
}
