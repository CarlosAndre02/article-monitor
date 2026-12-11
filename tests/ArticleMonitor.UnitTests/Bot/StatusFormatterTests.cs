using ArticleMonitor.Bot.Presentation;
using ArticleMonitor.Contracts.Operations;

namespace ArticleMonitor.UnitTests.Bot;

public class StatusFormatterTests
{
    private const int MaxDescriptionLength = 4096;

    private static readonly DateTimeOffset StartedAt = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly long Unix = StartedAt.ToUnixTimeSeconds();

    [Fact]
    public void Each_source_shows_its_latest_run()
    {
        var reply = StatusFormatter.Status(Status(
            Source("g1", Run("Succeeded", added: 12)),
            Source("folha", Run("Succeeded", added: 1, possibleGap: true, degraded: true)),
            Source("estadao", Run("Failed", added: 0)),
            Source("novo", lastRun: null)));

        Assert.Equal(
            $"✅ **g1** · <t:{Unix}:R> · concluída · 12 novos\n"
            + $"⚠️ **folha** · <t:{Unix}:R> · concluída · 1 novo · possível lacuna · conteúdo degradado\n"
            + $"❌ **estadao** · <t:{Unix}:R> · falhou · 0 novos\n"
            + "⚪ **novo** · nunca coletada",
            Assert.Single(reply.Embeds).Description);
    }

    [Fact]
    public void Shows_the_keywords_and_the_embedding_backlog()
    {
        var embed = Assert.Single(StatusFormatter.Status(Status(Source("g1", lastRun: null))).Embeds);

        Assert.Equal(
            [("Palavras", "5 prontas · 1 pendentes · 2 com falha"), ("Artigos esperando embedding", "1.234")],
            embed.Fields.Select(field => (field.Name, field.Value)));
    }

    [Fact]
    public void A_disabled_source_and_an_unknown_status_are_said_as_they_are()
    {
        var reply = StatusFormatter.Status(Status(Source("g1", Run("Paused*", added: 3), isEnabled: false)));

        Assert.Equal(
            $"❔ **g1** · <t:{Unix}:R> · Paused\\* · 3 novos · desabilitada",
            Assert.Single(reply.Embeds).Description);
    }

    [Fact]
    public void Without_sources_it_says_the_worker_has_not_run()
    {
        var reply = StatusFormatter.Status(Status());

        Assert.Equal("Nenhuma fonte registrada: o worker ainda não rodou.", Assert.Single(reply.Embeds).Description);
    }

    [Fact]
    public void Many_long_sources_still_fit_in_the_embed()
    {
        var name = new string('a', 50);
        var sources = Enumerable.Range(0, StatusFormatter.MaxSources + 5)
            .Select(_ => Source(name, Run("PartiallySucceeded", int.MaxValue, true, true), isEnabled: false))
            .ToArray();

        var description = Assert.Single(StatusFormatter.Status(Status(sources)).Embeds).Description;

        Assert.InRange(description.Length, 1, MaxDescriptionLength);
        Assert.EndsWith("… e mais 5 fontes", description, StringComparison.Ordinal);
    }

    private static StatusResponse Status(params SourceStatusResponse[] sources) =>
        new(sources, new KeywordCountsResponse(5, 1, 2), 1234);

    private static SourceStatusResponse Source(string source, RunSummaryResponse? lastRun, bool isEnabled = true) =>
        new(source, isEnabled, lastRun);

    private static RunSummaryResponse Run(
        string status, int added, bool possibleGap = false, bool degraded = false) =>
        new(1, status, StartedAt, StartedAt.AddMinutes(2), added, 0, possibleGap, degraded);
}
