using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Scoring;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArticleMonitor.Infrastructure.Persistence.Configurations;

/// <summary>
/// One embedding per article, in a table of its own: retention drops it with a delete and a new model replaces it,
/// neither rewriting the article. Removing the article removes it.
/// </summary>
internal sealed class ArticleEmbeddingConfiguration : IEntityTypeConfiguration<ArticleEmbedding>
{
    public void Configure(EntityTypeBuilder<ArticleEmbedding> builder)
    {
        builder.ToTable("ArticleEmbeddings");
        builder.HasKey(embedding => embedding.ArticleId);
        builder.Property(embedding => embedding.ArticleId).ValueGeneratedNever();

        builder.Property(embedding => embedding.Model).HasMaxLength(ArticleEmbedding.ModelMaxLength).IsRequired();
        builder.Property(embedding => embedding.Vector)
            .HasConversion(ValueMappings.EmbeddingConverter)
            .HasColumnType(ValueMappings.EmbeddingColumnType)
            .IsRequired();

        // The last article embedded with a model is the next run's starting point: a seek on this narrow index.
        builder.HasIndex(embedding => new { embedding.Model, embedding.ArticleId });

        builder.HasOne<Article>()
            .WithOne()
            .HasForeignKey<ArticleEmbedding>(embedding => embedding.ArticleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
