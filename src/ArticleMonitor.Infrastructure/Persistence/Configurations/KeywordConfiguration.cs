using ArticleMonitor.Domain.Keywords;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArticleMonitor.Infrastructure.Persistence.Configurations;

/// <summary>
/// Every table derived from a keyword (term cloud, heat, feedback) references it with
/// <see cref="DeleteBehavior.Cascade"/>: removing a keyword removes everything generated from it.
/// </summary>
internal sealed class KeywordConfiguration : IEntityTypeConfiguration<Keyword>
{
    private const int StatusMaxLength = 16;

    // The key is already folded by the domain. A binary collation makes the database compare it exactly as the
    // domain does; the default one would also ignore case on its own rules.
    private const string ExactCollation = "Latin1_General_100_BIN2";

    public void Configure(EntityTypeBuilder<Keyword> builder)
    {
        builder.ToTable("Keywords");
        builder.HasKey(keyword => keyword.Id);

        builder.Property(keyword => keyword.Text).HasMaxLength(KeywordText.MaxLength).IsRequired();
        builder.Property(keyword => keyword.ComparisonKey)
            .HasMaxLength(KeywordText.MaxLength)
            .UseCollation(ExactCollation)
            .IsRequired();
        builder.HasIndex(keyword => keyword.ComparisonKey).IsUnique();

        builder.Property(keyword => keyword.Description).HasMaxLength(KeywordDescription.MaxLength);
        builder.Property(keyword => keyword.Status).HasConversion<string>().HasMaxLength(StatusMaxLength);
    }
}
