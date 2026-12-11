using ArticleMonitor.Application.Operations;
using ArticleMonitor.Domain.Collection;
using ArticleMonitor.Domain.Keywords;
using ArticleMonitor.Domain.Sources;
using ArticleMonitor.Infrastructure.Alerts;

namespace ArticleMonitor.UnitTests.Infrastructure;

public class OpsAlertMessageTests
{
    private const int DiscordMessageMaxLength = 2000;

    [Fact]
    public void A_failed_run_says_where_its_logs_are()
    {
        var alert = new CollectionRunAlert("g1", 42, RunStatus.Failed, false, false, 0, 0, 3, 12, 0, 0);

        Assert.Equal(
            "⚠️ Coleta de g1 falhou · execução 42\n"
            + "descobertos 0 · novos 0 · falhas 3 · bloqueados pelo robots.txt 12\n"
            + "Logs no Seq: `RunId = 42`",
            OpsAlertMessage.For(alert));
    }

    [Fact]
    public void A_run_with_a_gap_and_degraded_content_names_both()
    {
        var alert = new CollectionRunAlert("folha", 57, RunStatus.Succeeded, true, true, 500, 180, 0, 0, 12, 41);

        Assert.StartsWith(
            "⚠️ Coleta de folha terminou com possível lacuna e conteúdo degradado · execução 57\n"
            + "descobertos 500 · novos 180 · falhas 0 · só lead 41 · extrator genérico 12\n",
            OpsAlertMessage.For(alert),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_keyword_is_shown_escaped_and_on_one_line()
    {
        var alert = new KeywordFailedAlert(7, "**Selic**\n<@123>‮ [x](y)", GenerationFailure.Timeout, 5);

        Assert.Equal(
            @"⚠️ A nuvem da palavra 7 (\*\*Selic\*\* \<@123\> \[x\]\(y\)) falhou depois de 5 tentativas: "
            + "o modelo não respondeu a tempo. Gere de novo com `/palavra nuvem`.",
            OpsAlertMessage.For(alert));
    }

    [Fact]
    public void The_embedding_stall_and_its_end_are_told_apart()
    {
        Assert.StartsWith(
            "⚠️ O embedding falhou 5 vezes seguidas",
            OpsAlertMessage.For(new EmbeddingStalledAlert(5)),
            StringComparison.Ordinal);
        Assert.Equal(
            "✅ O embedding voltou a funcionar, depois de 7 falhas seguidas.",
            OpsAlertMessage.For(new EmbeddingRecoveredAlert(7)));
    }

    [Fact]
    public void A_retention_failure_says_the_database_keeps_growing()
    {
        Assert.Equal(
            "⚠️ A retenção falhou 3 vezes seguidas: o banco continua crescendo. Veja os logs do worker.",
            OpsAlertMessage.For(new RetentionFailedAlert(3)));
    }

    [Fact]
    public void The_longest_alert_fits_in_a_message()
    {
        var keyword = new string('*', KeywordText.MaxLength);
        OpsAlert[] alerts =
        [
            new KeywordFailedAlert(int.MaxValue, keyword, GenerationFailure.InvalidResponse, int.MaxValue),
            new CollectionRunAlert(
                new string('a', SourceKey.MaxLength), long.MaxValue, RunStatus.Failed, true, true,
                int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue),
        ];

        Assert.All(alerts, alert => Assert.InRange(OpsAlertMessage.For(alert).Length, 1, DiscordMessageMaxLength));
    }
}
