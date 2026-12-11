# Operação: alertas e `/status`

O worker avisa num canal do Discord, o `#ops`, quando algo pede ação: uma coleta que falhou ou pode ter perdido artigos, conteúdo degradado, uma nuvem que esgotou as tentativas, o embedding parado ou a retenção falhando. O `/status` do bot mostra, a qualquer momento, a última execução de cada fonte e o que espera no pipeline.

- **Requisitos atendidos:** [R9](../requirements.md#r9-operação).
- **Decisões:** [ADR 0015](../adr/0015-alertas-por-webhook-do-worker.md) (o worker posta por webhook) e [0014](../adr/0014-entrega-aos-canais-pelo-bot.md) (o `/status` vem pela API, como as entregas aos canais).
- **Features usadas:** o registro das execuções da [coleta](coleta.md#5-fechamento-da-execução), as tentativas da [nuvem](nuvem-de-termos.md), a espera do [embedding](relevancia.md) e a [retenção](retencao.md).

## 1. Alertas

`OpsAlert` e `IOpsAlerts` (Application/Operations).

| Evento | Quem dispara | Quando |
| --- | --- | --- |
| Execução com falha, possível lacuna ou conteúdo degradado | `CollectSource` (Application) | Ao fechar a execução, depois de gravá-la. Um alerta só, com todos os motivos |
| Nuvem que esgotou as tentativas | `TermCloudGeneration` (Application) | Quando a palavra vira `Failed` e a gravação passa, nos dois caminhos: a 5ª falha e as tentativas que nunca gravaram resultado |
| Embedding parado | `EmbeddingWorker` (Worker) | Na 5ª falha seguida, uma vez só |
| Embedding de volta | `EmbeddingWorker` (Worker) | Na primeira passada que funciona depois de um alerta de parada |
| Retenção falhando | `RetentionWorker` (Worker) | Na 3ª falha seguida, uma vez só ([Retenção](retencao.md#5-agenda-e-falhas)) |

- **O que precisa de atenção** é regra do Domain (`CollectionRun.NeedsAttention`): `Failed`, `PossibleGap` ou `DegradedContent`.
- **Não alertam:**
  - uma execução `PartiallySucceeded` sem lacuna nem degradação, porque uma página com erro é comum e já está no log;
  - uma `Interrupted`, porque é o desligamento normal e a próxima execução cobre a mesma janela;
  - as falhas do embedding antes da 5ª, porque o Ollama reiniciando não pede ninguém;
  - as duas primeiras falhas seguidas da retenção, porque logo depois do boot o banco pode ainda não estar no ar.
- **robots.txt inacessível** não tem alerta próprio: um 5xx do robots.txt bloqueia o host inteiro, e a execução fecha `Failed` ou com conteúdo degradado.
- O alerta sai depois de gravado o que ele descreve, então nunca aponta para uma execução que não existe.

## 2. Envio ao Discord

`DiscordWebhookAlerts`, `OpsAlertMessage` e `NoOpsAlerts` (Infrastructure/Alerts).

- **Configuração:** `Alerts:DiscordWebhookUrl`, o webhook do canal de operação. Sem ele, o worker registra `NoOpsAlerts`, e os eventos ficam só no log. Preenchido, precisa ser um webhook HTTPS do Discord (`https://discord.com/api/webhooks/...`, também `discordapp.com`), ou o worker não sobe. Qualquer outro endereço receberia os alertas.
- **A URL é um segredo:** quem a tem posta no canal. Ela vem de user-secrets ou de `Alerts__DiscordWebhookUrl` e nunca vai para o log:
  - o cliente HTTP do webhook não tem os loggers da `IHttpClientFactory`, que escreveriam a URL;
  - uma falha registra só o tipo da exceção, porque a mensagem ou as exceções internas poderiam trazer o endereço.
- **Uma tentativa, com 10 s:** um alerta que não sai (Discord fora, webhook apagado, `429`) vira um `Warning` com o tipo do alerta e o status. O `IOpsAlerts` nunca lança exceção, nem no desligamento, então uma falha de alerta nunca interrompe a coleta.
- **Cliente próprio:** fora do pipeline do coletor. As regras de lá (robots.txt, endereços públicos, limite por host) são para as fontes.

### Mensagem

```
⚠️ Coleta de g1 falhou · execução 42
descobertos 0 · novos 0 · falhas 3 · bloqueados pelo robots.txt 12
Logs no Seq: `RunId = 42`

⚠️ Coleta de folha terminou com possível lacuna e conteúdo degradado · execução 57
descobertos 500 · novos 180 · falhas 0 · só lead 41 · extrator genérico 12
Logs no Seq: `RunId = 57`

⚠️ A nuvem da palavra 7 (Selic) falhou depois de 5 tentativas: o modelo não respondeu a tempo. Gere de novo com `/palavra nuvem`.
⚠️ O embedding falhou 5 vezes seguidas: artigos e palavras novos não estão sendo pontuados. O Ollama está no ar?
✅ O embedding voltou a funcionar, depois de 7 falhas seguidas.
⚠️ A retenção falhou 3 vezes seguidas: o banco continua crescendo. Veja os logs do worker.
```

- **Só o que é confiável:** a chave da fonte (vem do código), os contadores e o `RunId`, que leva aos logs da execução ([observability.md](../observability.md#escopo-da-execução)). Nunca título, trecho ou o resumo de erros da execução, que trazem texto das fontes.
- **A palavra é digitada por pessoas:** sai numa linha, sem caracteres invisíveis e com o markdown escapado, pela mesma regra do bot ([Segurança](bot-discord.md#segurança)).
- Toda mensagem sai com `allowed_mentions` vazio: nada notifica ninguém por menção.
- Os contadores de bloqueio, só lead e extrator genérico só aparecem quando passam de zero. A maior mensagem possível fica bem abaixo dos 2.000 caracteres do Discord.

## 3. `/status`

`GET /status` (`StatusEndpoints`, API); `IOperationsQueries` (Application/Operations); `OperationsQueries` (Infrastructure); `StatusModule` e `StatusFormatter` (Bot).

- **Quem usa:** só quem tem **Gerenciar servidor**, como o `/palavra`, com resposta efêmera.
- **Por fonte**, em ordem de chave: a última execução (o estado, há quanto tempo começou, os artigos novos, lacuna e conteúdo degradado), "nunca coletada" ou "desabilitada". O horário aparece relativo e no fuso de quem lê.
- **Palavras** por estado: prontas, pendentes e com falha.
- **Artigos esperando embedding:** os coletados depois do mais recente já embutido. Crescendo, o embedding está parado ou atrasado, e o score espera por ele.
- **Fica de fora a próxima coleta:** a agenda é configuração do worker (`Collector:Schedule`), e a API teria de duplicá-la.
- **Custo:** um `TOP 1` por fonte no índice `(SourceId, StartedAt)` das execuções, uma contagem na tabela de palavras (uma linha por palavra), e o fim da chave dos embeddings mais uma faixa na chave dos artigos.
- Uma linha de fonte tem até cerca de 150 caracteres. O embed mostra até 25 fontes, dentro dos 4.096 de uma descrição, e diz quantas ficaram de fora.

## Pipeline da API

A autenticação e o formato dos erros são os da API ([Pipeline da API](palavras-chave.md#pipeline-da-api)). O `GET /status` não tem parâmetros.
