# Observabilidade

Como saber o que o worker, a API e o bot fizeram, por que algo deu errado e quanto recurso usam. Atende o [R9](requirements.md#r9-operação).

A tabela `CollectionRuns` é o registro de cada execução: status, motivo de parada, possível lacuna, contadores e o resumo dos erros. Os logs completam esse registro com o detalhe de cada artigo, página e requisição.

## Logs

Todo log é escrito com `[LoggerMessage]`, então os valores da mensagem (`{Source}`, `{PageUrl}`, `{Status}`) viram campos estruturados, pesquisáveis sem depender do texto.

### Escopo da execução

`CollectSource` abre um escopo de log com `Source` (a chave da fonte) e `RunId` (o `Id` da linha em `CollectionRuns`) assim que a execução é gravada. Todo log escrito durante a execução leva esses dois campos, venha de que classe vier: extração, robots.txt, pipeline HTTP. Assim, a partir de uma linha de `CollectionRuns` com falha, os logs dela são encontrados por `RunId`.

O escopo acompanha o fluxo assíncrono, então as fontes coletadas em paralelo não misturam os campos. Logs fora de uma execução, como os da agenda e do preparo, não têm esses campos.

### Duração

Cada passada registra quanto tempo levou, no campo `Elapsed`: a coleta de cada fonte, o ciclo de coleta, o score, o embedding, a geração da nuvem e a retenção. O nome é o mesmo em todos, então uma consulta serve para qualquer etapa. No ciclo, as fontes rodam em paralelo, então o tempo é até a mais lenta terminar.

### Banco

O EF Core refaz uma operação que falhou por um erro transitório (`EnableRetryOnFailure`). O aviso do retry é elevado a Warning, com o motivo e a espera até a próxima tentativa: no nível padrão dele, o filtro `Microsoft.EntityFrameworkCore: Warning` o esconderia, e uma queda curta do banco que se resolve sozinha não deixaria rastro. O resto do EF Core (inicialização do contexto, comandos) continua escondido.

### Destino

[Telemetry.cs](../src/ArticleMonitor.Infrastructure/Observability/Telemetry.cs), usado pelo worker e pela API. O bot tem uma cópia igual ([Telemetry.cs](../src/ArticleMonitor.Bot/Observability/Telemetry.cs)), porque só referencia os contratos ([ADR 0013](adr/0013-bot-discord-net-e-contracts.md)):

- **Console**: sempre, com data e hora.
- **Coletor OTLP**: quando `OTEL_EXPORTER_OTLP_ENDPOINT` está configurado. Os logs vão com os campos estruturados e os do escopo, e as [métricas](#métricas) vão junto. As demais configurações seguem as variáveis padrão do OpenTelemetry, como `OTEL_EXPORTER_OTLP_PROTOCOL`.
- Sem o endpoint, o processo roda igual, só com o console e sem métricas.
- Cada processo se identifica no `service.name`: `article-monitor-worker`, `article-monitor-api` ou `article-monitor-bot`.

Em `Development`, o `appsettings.Development.json` de cada processo aponta para o Seq do `compose.yaml`. Fora dele, o endpoint vem de variável de ambiente. O OTLP é um padrão, então trocar o Seq por outro coletor muda só a configuração.

Se o coletor estiver fora do ar, os logs e as métricas que iriam para ele se perdem, sem afetar a coleta.

## Métricas

Exportadas pelo mesmo `Telemetry.cs` dos logs, a cada 60 s (o padrão do OpenTelemetry). Cada processo manda os medidores que emite, desta lista:

| Medidor | O que responde |
| --- | --- |
| `System.Runtime` | Memória (`dotnet.process.memory.working_set`), CPU (`dotnet.process.cpu.time`), GC, thread pool e exceções do processo |
| `ArticleMonitor.*` | Os próprios da aplicação: o tamanho do banco |
| `System.Net.Http` | Duração das chamadas por host: sites das fontes, Ollama, Anthropic, a API (pelo bot) e o webhook |
| `Microsoft.AspNetCore.Hosting` | Requisições da API, com duração e status |
| `Polly` | Retries, timeouts e circuit breaker de cada pipeline de resiliência |

- **Temporalidade delta**: `OTEL_EXPORTER_OTLP_METRICS_TEMPORALITY_PREFERENCE=Delta`, no `appsettings.Development.json` ao lado do endpoint. O Seq trata as métricas cumulativas como gauges, que viram uma linha que só sobe. É configuração, não código, porque depende do coletor.
- **Tamanho do banco**: `articlemonitor.database.size`, em bytes, lido pelo worker a cada 15 min dos metadados do SQL Server (`sys.database_files`). A tag `file` separa dados (`data`) e log (`log`), e `space` separa o alocado no disco (`allocated`) do usado (`used`). O alocado não diminui quando a retenção apaga, então os dois contam histórias diferentes. O log também é medido: em recovery `FULL`, o padrão do SQL Server, ele só é esvaziado a cada checkpoint enquanto não há backup completo. Com backups completos sem backup do log, cresce sem limite. Uma leitura que falha gera um Warning, sem alerta. Com um login sem `sa`, ele precisa enxergar `sys.database_files` e o `FILEPROPERTY`, ou ter `VIEW DATABASE STATE`.
- **Fora daqui**: os containers (SQL Server, Seq) não mandam métricas. O `docker stats` mostra o consumo deles na hora, sem histórico.

## Alertas

O que pede ação chega ao canal `#ops` do Discord, postado pelo worker num webhook: coleta com falha ou lacuna, conteúdo degradado, nuvem que esgotou as tentativas, embedding parado e a volta dele. Os eventos, a mensagem e o que nunca entra nela estão em [operacao.md](features/operacao.md). Sem webhook configurado, os mesmos eventos ficam só nos logs abaixo.

## Seq

Sobe com o `docker compose up -d`, em `127.0.0.1:5341`.

- **Interface**: http://localhost:5341, usuário `admin`. A senha vem de `SEQ_ADMIN_PASSWORD`, no `.env`, e só é lida quando o volume está vazio. Depois disso, ela é trocada no próprio Seq.
- **Ingestão**: OTLP por HTTP/protobuf em `/ingest/otlp`, só com API key. Sem ela, qualquer processo da máquina poderia gravar ou forjar logs. A key tem só a permissão `Ingest` e vai no header `X-Seq-ApiKey`, configurado em `OTEL_EXPORTER_OTLP_HEADERS` (`X-Seq-ApiKey=<key>`). É um segredo: user-secrets, compartilhados pelos três processos, ou variável de ambiente. Sem a key, os logs não chegam ao Seq e os processos seguem iguais.
- **Exigência da key**: o `compose.yaml` liga `SEQ_FIRSTRUN_REQUIREAUTHENTICATIONFORHTTPINGESTION`, lida só com o volume vazio. Num volume que já existia, ela é ligada nas configurações do próprio Seq.
- **Retenção**: o Seq guarda tudo até que uma política de retenção seja criada nas configurações dele. Sem ela, o volume cresce sem limite.
- **Métricas**: chegam pelo mesmo endpoint e com a mesma API key dos logs, e aparecem na tela Metrics, agrupadas por `service.name`. Um gráfico, como a memória do worker ao longo do dia, pode ir para um dashboard. O Seq descarta amostras que chegam com mais de 10 min de atraso.

Consultas úteis, combinadas com o filtro de nível da interface:

| Pergunta | Consulta |
| --- | --- |
| O que aconteceu na execução 42? | `RunId = 42` |
| Só a API | `@Resource.service.name = 'article-monitor-api'` |
| Interações do Discord que falharam | `@Message like 'Interaction % failed%'` |
| API indisponível para o bot, ou chave recusada | `@Resource.service.name = 'article-monitor-bot' and @Level in ['Warning', 'Error']` |
| Artigos enviados a um canal, ou um canal pausado | `@Resource.service.name = 'article-monitor-bot' and has(ChannelId)` |
| Alertas enviados ao `#ops`, ou que não saíram | `@Message like 'Alert %'` |
| Cadastros e remoções de uma palavra | `KeywordId = 7` |
| Tudo de uma fonte | `Source = 'g1'` |
| Fim da coleta de cada fonte, com contagens e tempo | `@Message like 'Collection of % finished%'` |
| Duração dos ciclos de coleta | `@Message like '% collection cycle finished%'` |
| Banco instável, mesmo que tenha se recuperado | `@Message like 'A transient exception occurred%'` |
| Extrações lentas | `@Message like 'Extractor % took %'` |
| Passadas do score, com tempo e contagens | `@Message like 'Scored %'` |
| Palavras pontuadas de novo por mudança da regra | `@Message like '%scoring again with version%'` |
| Lotes de artigos embutidos, com tempo | `@Message like 'Embedded % articles%'` |
| Embedding de uma palavra | `@Message like 'Embedded keyword%' and KeywordId = 7` |
| Falhas do embedding, com o motivo | `@Message like 'Embedding % failed%'` |
| Embedding parado, com o score esperando | `@Message like 'Embedding failed % times in a row%'` |
| Páginas de um host | `PageUrl like 'https://g1.globo.com/%'` |
