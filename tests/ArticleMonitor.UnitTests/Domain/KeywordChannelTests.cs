using ArticleMonitor.Domain.Channels;

namespace ArticleMonitor.UnitTests.Domain;

public class KeywordChannelTests
{
    private const ulong Channel = 1_234_567_890_123_456_789;
    private const ulong OtherChannel = 987_654_321_098_765_432;
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_channel_starts_at_the_newest_article_with_its_digest_to_send()
    {
        var channel = KeywordChannel.Link(7, Channel, 0.7m, newestArticleId: 120, Now);

        Assert.Equal(
            (7, Channel, 0.7m, Now), (channel.KeywordId, channel.ChannelId, channel.MinRelevance, channel.LinkedAt));
        Assert.Equal((120L, 120L), (channel.StartArticleId, channel.DeliveredThroughArticleId));
        Assert.Null(channel.DigestDeliveredAt);
    }

    [Theory]
    [InlineData(0, 1UL, 0.7, 0)]
    [InlineData(1, 0UL, 0.7, 0)]
    [InlineData(1, 1UL, 1.01, 0)]
    [InlineData(1, 1UL, -0.01, 0)]
    [InlineData(1, 1UL, 0.7, -1)]
    public void An_invalid_link_is_refused(int keywordId, ulong channelId, double min, long newest) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => KeywordChannel.Link(keywordId, channelId, (decimal)min, newest, Now));

    [Theory]
    [InlineData(119, null)]
    [InlineData(120, DeliveryKind.Digest)]
    [InlineData(500, DeliveryKind.Digest)]
    public void The_digest_is_due_once_the_keyword_is_scored_through_the_start(long scoredThrough, DeliveryKind? due) =>
        Assert.Equal(due, NewChannel().Due(scoredThrough));

    [Fact]
    public void New_articles_are_due_after_the_digest_whatever_the_scoring_reached()
    {
        var channel = NewChannel();

        Assert.True(channel.TryCompleteDigest(Now));

        // Scoring again restarts the keyword's cursor; what was sent is not sent again.
        Assert.Equal(DeliveryKind.New, channel.Due(scoredThroughArticleId: 0));
    }

    [Fact]
    public void The_digest_is_recorded_once()
    {
        var channel = NewChannel();

        Assert.True(channel.TryCompleteDigest(Now));
        Assert.False(channel.TryCompleteDigest(Now.AddMinutes(1)));
        Assert.Equal(Now, channel.DigestDeliveredAt);
    }

    [Fact]
    public void Nothing_new_is_recorded_before_the_digest()
    {
        var channel = NewChannel();

        Assert.False(channel.TryAdvanceDelivery(130));
        Assert.Equal(120, channel.DeliveredThroughArticleId);
    }

    [Theory]
    [InlineData(130, true, 130)]
    [InlineData(120, true, 120)]
    [InlineData(119, false, 120)]
    public void The_delivery_cursor_never_goes_back(long articleId, bool recorded, long cursor)
    {
        var channel = NewChannel();
        channel.TryCompleteDigest(Now);

        Assert.Equal(recorded, channel.TryAdvanceDelivery(articleId));
        Assert.Equal(cursor, channel.DeliveredThroughArticleId);
    }

    [Fact]
    public void A_paused_channel_is_due_nothing()
    {
        var channel = NewChannel();

        channel.Pause(ChannelPauseReason.ChannelNotFound, Now);

        Assert.Null(channel.Due(scoredThroughArticleId: 500));
        Assert.Equal((Now, ChannelPauseReason.ChannelNotFound), (channel.PausedAt, channel.PauseReason));
    }

    [Fact]
    public void Linking_the_same_channel_again_resumes_it_and_keeps_what_it_was_sent()
    {
        var channel = NewChannel();
        channel.TryCompleteDigest(Now);
        channel.TryAdvanceDelivery(130);
        channel.Pause(ChannelPauseReason.NoPermission, Now);

        channel.Relink(Channel, 0.5m, newestArticleId: 200, Now.AddDays(1));

        Assert.Equal((0.5m, 130L, Now), (channel.MinRelevance, channel.DeliveredThroughArticleId, channel.LinkedAt));
        Assert.Equal(DeliveryKind.New, channel.Due(scoredThroughArticleId: 200));
        Assert.Equal(((DateTimeOffset?)null, (ChannelPauseReason?)null), (channel.PausedAt, channel.PauseReason));
    }

    [Fact]
    public void Linking_another_channel_starts_over_with_a_digest()
    {
        var channel = NewChannel();
        channel.TryCompleteDigest(Now);
        channel.TryAdvanceDelivery(130);

        channel.Relink(OtherChannel, 0.7m, newestArticleId: 200, Now.AddDays(1));

        Assert.Equal(
            (OtherChannel, 200L, 200L),
            (channel.ChannelId, channel.StartArticleId, channel.DeliveredThroughArticleId));
        Assert.Equal((Now.AddDays(1), (DateTimeOffset?)null), (channel.LinkedAt, channel.DigestDeliveredAt));
        Assert.Null(channel.Due(scoredThroughArticleId: 199));
    }

    [Fact]
    public void An_invalid_relink_changes_nothing()
    {
        var channel = NewChannel();

        Assert.Throws<ArgumentOutOfRangeException>(() => channel.Relink(OtherChannel, 2m, 200, Now));

        Assert.Equal((Channel, 0.7m, 120L), (channel.ChannelId, channel.MinRelevance, channel.StartArticleId));
    }

    private static KeywordChannel NewChannel() => KeywordChannel.Link(7, Channel, 0.7m, newestArticleId: 120, Now);
}
