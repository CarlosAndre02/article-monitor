using ArticleMonitor.Domain.Keywords;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ArticleMonitor.Infrastructure.Persistence.Configurations;

/// <summary>
/// Every table derived from a keyword (term cloud, relevance, feedback) references it with
/// <see cref="DeleteBehavior.Cascade"/>: removing a keyword removes everything generated from it.
/// </summary>
internal sealed class KeywordConfiguration : IEntityTypeConfiguration<Keyword>
{
    private const int StatusMaxLength = 16;
    private const int FailureReasonMaxLength = 32;
    private const string RowVersion = "RowVersion";

    // The keys are already folded by the domain. A binary collation makes the database compare them exactly as the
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

        builder.Property(keyword => keyword.GenerationAttempts).HasDefaultValue(0);
        builder.Property(keyword => keyword.FailureReason)
            .HasConversion<string>()
            .HasMaxLength(FailureReasonMaxLength);
        builder.Property(keyword => keyword.CloudModel).HasMaxLength(Keyword.ModelMaxLength);
        builder.Property(keyword => keyword.ScoredThroughArticleId).HasDefaultValue(0L);
        builder.Property(keyword => keyword.ScoringVersion).HasDefaultValue(0);
        builder.Property(keyword => keyword.Embedding)
            .HasConversion((ValueConverter)ValueMappings.EmbeddingConverter)
            .HasColumnType(ValueMappings.EmbeddingColumnType);
        builder.Property(keyword => keyword.EmbeddingModel).HasMaxLength(Keyword.ModelMaxLength);

        // Only pending keywords are ever looked up by due time.
        builder.HasIndex(keyword => keyword.NextAttemptAt).HasFilter("[Status] = 'Pending'");

        // A save from a reader that lost a race (a generation requested again, or the keyword removed) fails
        // instead of overwriting the newer state.
        builder.Property<byte[]>(RowVersion).IsRowVersion();

        builder.OwnsMany(keyword => keyword.Terms, ConfigureTerms);
        builder.Navigation(keyword => keyword.Terms)
            .HasField("_terms")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }

    private static void ConfigureTerms(OwnedNavigationBuilder<Keyword, KeywordTerm> terms)
    {
        terms.ToTable("KeywordTerms", table =>
        {
            table.HasCheckConstraint("CK_KeywordTerms_Weight", "[Weight] >= 0 AND [Weight] <= 1");
            table.HasCheckConstraint(
                "CK_KeywordTerms_NegativeHasNoWeight",
                "([Kind] = 'Negative' AND [Weight] IS NULL) OR ([Kind] <> 'Negative' AND [Weight] IS NOT NULL)");
        });

        terms.WithOwner().HasForeignKey("KeywordId");
        terms.Property<int>("Id");
        terms.HasKey("Id");

        terms.Property(term => term.Term).HasMaxLength(KeywordTerm.MaxLength).IsRequired();
        terms.Property(term => term.ComparisonKey)
            .HasMaxLength(KeywordTerm.MaxLength)
            .UseCollation(ExactCollation)
            .IsRequired();
        terms.Property(term => term.Kind).HasConversion<string>().HasMaxLength(StatusMaxLength);
        terms.Property(term => term.Weight).HasPrecision(3, KeywordTerm.WeightDecimals);
        terms.HasIndex("KeywordId", nameof(KeywordTerm.ComparisonKey)).IsUnique();
    }
}
