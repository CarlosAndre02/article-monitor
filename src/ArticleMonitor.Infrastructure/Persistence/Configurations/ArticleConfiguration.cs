using ArticleMonitor.Domain.Articles;
using ArticleMonitor.Domain.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ArticleMonitor.Infrastructure.Persistence.Configurations;

internal sealed class ArticleConfiguration : IEntityTypeConfiguration<Article>
{
    private const int StatusMaxLength = 16;

    public void Configure(EntityTypeBuilder<Article> builder)
    {
        // The retention expires articles with a bulk update, which does not go through the entity.
        builder.ToTable("Articles", table => table.HasCheckConstraint(
            "CK_Articles_ExpiredContent",
            $"[ContentStatus] <> '{nameof(ContentStatus.Expired)}' OR [Content] IS NULL"));
        builder.HasKey(article => article.Id);

        builder.Property(article => article.Url).HasMaxLength(CanonicalUrl.MaxLength).IsRequired();
        builder.Property(article => article.UrlHash)
            .HasConversion(ValueMappings.UrlHashConverter, ValueMappings.UrlHashComparer)
            .HasColumnType($"binary({UrlHash.Length})")
            .IsRequired();
        builder.HasIndex(article => article.UrlHash).IsUnique();

        builder.Property(article => article.Title).HasMaxLength(ArticleHeadline.TitleMaxLength).IsRequired();
        builder.Property(article => article.Lead).HasMaxLength(ArticleHeadline.LeadMaxLength);
        builder.Property(article => article.Language).HasMaxLength(Article.LanguageMaxLength).IsRequired();
        builder.Property(article => article.Content)
            .HasConversion((ValueConverter)new BrotliTextConverter())
            .HasColumnType("varbinary(max)");
        builder.Property(article => article.ContentStatus).HasConversion<string>().HasMaxLength(StatusMaxLength);

        builder.HasOne<Source>()
            .WithMany()
            .HasForeignKey(article => article.SourceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(article => new { article.SourceId, article.PublishedAt });

        // The retention's two reads: the articles not expired past the window, the expired ones past the last cutoff.
        builder.HasIndex(article => new { article.ContentStatus, article.CollectedAt });
    }
}
