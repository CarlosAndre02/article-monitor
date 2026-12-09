using System.Globalization;
using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArticleMonitor.Infrastructure.Persistence.Configurations;

/// <summary>
/// One row per article × keyword with a lexical score worth storing. The key starts with the keyword because every
/// read is for one keyword; removing the keyword or the article removes the row.
/// </summary>
internal sealed class ArticleKeywordScoreConfiguration : IEntityTypeConfiguration<ArticleKeywordScore>
{
    // The domain exposes the matches read-only; EF needs a list it can fill.
    private const string MatchesField = "_matches";

    private static readonly string MinStored = LexicalScore.MinStored.ToString(CultureInfo.InvariantCulture);

    public void Configure(EntityTypeBuilder<ArticleKeywordScore> builder)
    {
        builder.ToTable("ArticleKeywordScores", table =>
        {
            table.HasCheckConstraint(
                "CK_ArticleKeywordScores_Lexical", $"[Lexical] >= {MinStored} AND [Lexical] <= 1");
            table.HasCheckConstraint("CK_ArticleKeywordScores_Semantic", "[Semantic] >= 0 AND [Semantic] <= 1");
            table.HasCheckConstraint("CK_ArticleKeywordScores_Relevance", "[Relevance] >= 0 AND [Relevance] <= 1");
        });
        builder.HasKey(score => new { score.KeywordId, score.ArticleId });

        builder.Property(score => score.Relevance).HasPrecision(3, LexicalScore.Decimals);
        builder.Property(score => score.Lexical).HasPrecision(3, LexicalScore.Decimals);
        builder.Property(score => score.Semantic).HasPrecision(3, LexicalScore.Decimals);

        // The explanation is only read whole, with its score: JSON keeps it in the row instead of a table of its own.
        builder.Ignore(score => score.Matches);
        builder.ComplexCollection<List<TermMatch>, TermMatch>(MatchesField, matches => matches.ToJson("Matches"));

        builder.HasOne<Keyword>()
            .WithMany()
            .HasForeignKey(score => score.KeywordId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Article>()
            .WithMany()
            .HasForeignKey(score => score.ArticleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
