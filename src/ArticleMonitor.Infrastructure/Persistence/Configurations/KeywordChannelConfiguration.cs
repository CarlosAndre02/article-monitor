using ArticleMonitor.Domain.Channels;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Scoring;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ArticleMonitor.Infrastructure.Persistence.Configurations;

/// <summary>
/// One row per keyword with a channel, keyed by the keyword: at most one channel each, gone with the keyword. Every
/// read takes the whole table or one row by its key, so it needs no other index.
/// </summary>
internal sealed class KeywordChannelConfiguration : IEntityTypeConfiguration<KeywordChannel>
{
    private const int PauseReasonMaxLength = 32;
    private const string RowVersion = "RowVersion";

    public void Configure(EntityTypeBuilder<KeywordChannel> builder)
    {
        builder.ToTable("KeywordChannels", table => table.HasCheckConstraint(
            "CK_KeywordChannels_MinRelevance", "[MinRelevance] >= 0 AND [MinRelevance] <= 1"));
        builder.HasKey(channel => channel.KeywordId);
        builder.Property(channel => channel.KeywordId).ValueGeneratedNever();

        // A Discord id is an unsigned 64-bit number; a bigint holds it with the same bits, and every id issued
        // until 2084 fits its positive half.
        builder.Property(channel => channel.ChannelId)
            .HasConversion(id => (long)id, value => (ulong)value)
            .HasColumnType("bigint");
        builder.Property(channel => channel.MinRelevance).HasPrecision(3, LexicalScore.Decimals);
        builder.Property(channel => channel.PauseReason)
            .HasConversion<string>()
            .HasMaxLength(PauseReasonMaxLength);

        // A delivery acknowledged while the channel is linked again fails instead of moving the new link's cursor.
        builder.Property<byte[]>(RowVersion).IsRowVersion();

        builder.HasOne<Keyword>()
            .WithOne()
            .HasForeignKey<KeywordChannel>(channel => channel.KeywordId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
