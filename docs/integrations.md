# Integrações

Os serviços externos com que o article-monitor conversa: o que cada um faz no sistema, como se configura, como falha e o que vai para ele. As regras de cada uso ficam nos documentos das features, linkados em cada seção.

| Serviço | Para quê | Processo | Biblioteca | Obrigatório |
| --- | --- | --- | --- | --- |
| [SQL Server](#sql-server) | Banco único do sistema | Worker, API | EF Core (`Microsoft.EntityFrameworkCore.SqlServer`) | Sim |
| [Sites de notícias](#sites-de-notícias) | Listar e ler os artigos | Worker | `HttpClient`, `System.ServiceModel.Syndication`, AngleSharp, SmartReader | Sim |
| [Anthropic](#anthropic) | Gerar a nuvem de termos (LLM) | Worker | `Anthropic` + `Microsoft.Extensions.AI` | Não: o Ollama substitui |
| [Ollama](#ollama) | Embeddings da relevância; LLM local alternativo | Worker | OllamaSharp + `Microsoft.Extensions.AI` | Sim, para o score |
| [Discord (bot)](#discord-bot) | Comandos e entrega aos canais | Bot | Discord.Net | Sim, para usar pelo Discord |
| [Discord (webhook)](#discord-webhook) | Alertas no `#ops` | Worker | `HttpClient` | Não |
| [Seq (OTLP)](#seq-otlp) | Logs estruturados e métricas | Worker, API, Bot | OpenTelemetry | Não |

O bot não acessa o banco nem os serviços do worker: ele só fala com o Discord e com a API ([ADR 0013](adr/0013-bot-discord-net-e-contracts.md)).

## Segredos

Nenhum segredo fica no `appsettings.json`. Em desenvolvimento eles vão em user-secrets ([README](../README.md#setup)). Fora dele, em variáveis de ambiente.

| Chave | Variável de ambiente | Processo | Dá acesso a |
| --- | --- | --- | --- |
| `ConnectionStrings:ArticleMonitor` | `ConnectionStrings__ArticleMonitor` | Worker, API | Banco |
| `ANTHROPIC_API_KEY` | `ANTHROPIC_API_KEY` | Worker | Conta da Anthropic, que é cobrada por uso |
| `Alerts:DiscordWebhookUrl` | `Alerts__DiscordWebhookUrl` | Worker | Postar no `#ops` |
| `Discord:Token` | `Discord__Token` | Bot | Controle total do bot |
| `Api:Key` / `ArticleMonitorApi:Key` | `Api__Key` / `ArticleMonitorApi__Key` | API / Bot | A API inteira |

Um segredo vazado se resolve no próprio serviço: gerar outra chave na Anthropic, outro token no Developer Portal, apagar e recriar o webhook, trocar a senha do `sa`.

## SQL Server

SQL Server 2025 Express, pelo `compose.yaml` ([ADR 0001](adr/0001-stack-dotnet-sql-server.md), [0002](adr/0002-tres-processos-e-um-banco.md)).

- **Rede:** só em `127.0.0.1:1433`. A senha do `sa` vem de `MSSQL_SA_PASSWORD`, no `.env`.
- **Memória:** `MSSQL_MEMORY_LIMIT_MB` de 2 GB. Sem limite, o SQL Server ocupa a memória da máquina toda como cache.
- **Tamanho:** o Express do SQL Server 2025 limita cada banco a 50 GB. A [retenção](features/retencao.md) mantém o banco bem abaixo disso.
- **Schema:** só por migrations (`dotnet ef database update`). Os processos não criam nem alteram tabelas ao iniciar.
- **Falhas passageiras:** o EF Core repete os comandos com `EnableRetryOnFailure`. Operações com transação explícita rodam dentro da `ExecutionStrategy`, para que a repetição refaça a transação inteira.
- **Testes:** os de integração sobem o próprio container pelo Testcontainers e nunca tocam o banco do Compose ([test.md](test.md)).

Consultas pelo terminal usam o `sqlcmd` do próprio container:

```bash
docker compose exec sqlserver sh -c \
  '/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d ArticleMonitor -Q "SELECT 1"'
```

## Sites de notícias

O worker lê os feeds RSS e as páginas de cada fonte. Cada fonte é um módulo com os hosts permitidos e os feeds dela ([sources.md](sources.md)). Toda requisição passa pelo pipeline HTTP do coletor, que nenhum módulo contorna ([coleta.md](features/coleta.md#pipeline-http)):

- **Identificação:** `Collector:Http:UserAgent`. O produto é o token que o robots.txt de cada site procura.
- **robots.txt:** respeitado por host, conforme a RFC 9309, com cache de 24 h. Com o robots.txt fora do ar, o host fica bloqueado, e a nova tentativa vem em 10 min.
- **Rate limit:** `Collector:Http:RequestsPerSecondPerHost`, 1 por segundo, contando as repetições.
- **Resiliência:** 3 repetições com backoff, 10 s por tentativa e circuit breaker por host. Respeita `Retry-After`.
- **Segurança:** só HTTPS, e só endereços públicos, checados no endereço efetivamente conectado. Uma fonte não consegue levar o coletor à rede interna (SSRF).
- **Tamanho:** até 5 MB por resposta e 2 MB por página de artigo.
- **Feeds:** GET condicional (ETag/If-Modified-Since), para não baixar de novo um feed sem novidade.
- **Falha:** uma página que não baixa grava o artigo só com título e lead. Uma fonte fora do ar não afeta as outras, e a execução fica registrada em `CollectionRuns`, com alerta no `#ops`.

Os termos de uso de cada site importam: o projeto guarda texto, analisa com modelos e acessa de forma automatizada. Os testes ao vivo (`ArticleMonitor.LiveTests`) conferem cada módulo contra o site real, sem gravar o texto.

## Anthropic

O LLM padrão da nuvem de termos: Claude Haiku 5.5, escolhido na [comparação de modelos](adr/analyses/modelos-nuvem-de-termos.md) ([ADR 0009](adr/0009-provedores-do-llm.md)). Regras da geração em [nuvem-de-termos.md](features/nuvem-de-termos.md).

- **Configuração:** seção `Llm` (`Provider`, `Model`, `Timeout`). A chave vem só de `ANTHROPIC_API_KEY`, na raiz da configuração. Com `Provider = Anthropic` e sem chave, o worker não inicia.
- **Chamada:** resposta presa a um JSON schema, esforço de raciocínio `low` e até 8.000 tokens de saída. A temperatura fica no padrão, porque o Haiku 5.5 recusa outro valor.
- **O que é enviado:** só a palavra-chave e a descrição dela, entre delimitadores que as marcam como dados. Nenhum artigo vai para a Anthropic.
- **Custo:** uma chamada por geração de nuvem, e no máximo 5 tentativas por pedido. O custo acompanha o número de palavras cadastradas e não o de artigos.
- **Falhas:** o SDK repete 2 vezes os erros passageiros. Depois disso, a falha vira `ProviderUnavailable`, `Timeout` (`Llm:Timeout`, 3 min) ou `InvalidResponse`, e a palavra espera de 2 a 16 min pela próxima tentativa. Esgotadas as 5, ela fica `Failed`, com alerta no `#ops`.

Trocar de modelo ou de provedor é só configuração. Para comparar antes, o comando `cloud` do worker gera uma nuvem sem gravar ([README](../README.md#llm)).

## Ollama

Servidor local de modelos, instalado na máquina, fora do Docker, para usar a GPU. O worker usa o Ollama de dois jeitos, cada um com a sua seção e o seu cliente HTTP:

| Uso | Seção | Modelo | Limite de espera |
| --- | --- | --- | --- |
| Embeddings da [relevância](features/relevancia.md) ([ADR 0011](adr/0011-embeddinggemma-local.md)) | `Embedding` | `embeddinggemma` | `Embedding:Timeout`, 1 min por lote |
| LLM da nuvem, no lugar da Anthropic | `Llm` com `Provider = Ollama` | O de `Llm:Model`, ex. `gemma3:4b` | `Llm:Timeout`, 3 min |

- **Endereço:** `OllamaEndpoint` em cada seção, `http://localhost:11434` por padrão. O HTTP sem TLS é aceitável só na própria máquina.
- **Preparo:** `ollama pull embeddinggemma`, e o modelo do LLM, se for usado. Um modelo não baixado falha como Ollama indisponível.
- **O que é enviado:** palavras-chave e o texto dos artigos, que não saem da máquina.
- **Embeddings:** o vetor é cortado em 256 dimensões, o que o EmbeddingGemma suporta (Matryoshka). Os prompts seguem o formato desse modelo. Trocar o modelo pede prompts próprios e uma nova calibração de `Relevance:SimilarityLow` e `SimilarityHigh`. Palavras e artigos não expirados são embutidos de novo, e todas as palavras são pontuadas de novo ([reprocessamento](features/relevancia.md#5-reprocessamento)).
- **LLM local:** sem raciocínio e com temperatura 0,2. Na temperatura de conversa, um modelo pequeno inventa termos.
- **Falhas do embedding:** o worker espera de 30 s a 10 min entre as passadas e não pula nada. Na 5ª falha seguida, cerca de 8 min, sai um alerta no `#ops`, e outro quando o Ollama volta. A coleta e a nuvem seguem, e o score espera os artigos sem embedding.

Para conferir se o Ollama achou a GPU, use `journalctl -u ollama`.

## Discord (bot)

O bot conecta ao Gateway do Discord por uma conexão de saída, sem IP público nem porta aberta ([ADR 0013](adr/0013-bot-discord-net-e-contracts.md)). Guia de configuração em [discord.md](discord.md), regras em [bot-discord.md](features/bot-discord.md) e [canais.md](features/canais.md).

- **Application:** uma por ambiente no Developer Portal, cada uma com o seu token. Duas instâncias com o mesmo token respondem e enviam tudo em dobro.
- **Intent:** só `Guilds`, que não é privilegiado. Comandos, autocomplete e botões chegam como interações.
- **Comandos:** registrados no servidor de `Discord:GuildId`, onde aparecem na hora.
- **Convite:** escopos `bot` e `applications.commands`. Permissões Ver canais, Enviar mensagens, Enviar mensagens em tópicos e Inserir links, para os canais que recebem artigos.
- **Mensagens:** todas com `allowed_mentions` vazio, e o texto das fontes é sanitizado antes de exibido.
- **Limites do Discord:** 3 s para responder a uma interação, 6.000 caracteres por mensagem e 100 no `custom_id`. O que cada um muda no bot está em [discord.md](discord.md#limites-do-discord-que-moldam-o-bot).
- **Fora do ar:** nada se perde. O que cada canal já recebeu fica no banco, e os pendentes saem quando o bot volta.

## Discord (webhook)

O worker posta os alertas de operação num webhook do canal `#ops`, sem passar pelo bot ([ADR 0015](adr/0015-alertas-por-webhook-do-worker.md)). Eventos e mensagens em [operacao.md](features/operacao.md), e a criação do webhook em [discord.md](discord.md#canal-de-operação-ops).

- **Configuração:** `Alerts:DiscordWebhookUrl`, opcional. Sem ela, os alertas ficam só no log. Um endereço que não seja `https://discord.com/api/webhooks/...` (ou outro host do Discord) impede o worker de iniciar, para que os alertas não vão para outro lugar.
- **Envio:** uma tentativa, com 10 s de limite. Um alerta que não sai vai para o log, e o trabalho que o gerou continua.
- **Segredo:** a URL contém o token do webhook. O cliente HTTP dele não tem logs, e uma falha registra só o tipo do erro.
- **Menções:** `allowed_mentions` vazio.

## Seq (OTLP)

Os três processos mandam os logs e as métricas por OTLP quando `OTEL_EXPORTER_OTLP_ENDPOINT` está configurado. Em `Development`, o `appsettings.Development.json` aponta para o Seq do `compose.yaml` ([observability.md](observability.md)).

- **Endereço:** http://localhost:5341, com ingestão em `/ingest/otlp` (HTTP/protobuf). Só escuta em `127.0.0.1`.
- **Autenticação:** a ingestão exige uma API key com a permissão `Ingest`, enviada pelo header `X-Seq-ApiKey` que `OTEL_EXPORTER_OTLP_HEADERS` configura ([observability.md](observability.md#seq)).
- **Login:** usuário `admin`. A senha vem de `SEQ_ADMIN_PASSWORD`, lida só com o volume vazio.
- **Volume:** o Seq guarda tudo até ganhar uma política de retenção, criada na interface dele.
- **Fora do ar:** os logs e as métricas que iriam para ele se perdem, e os processos seguem iguais. O console sempre recebe os logs.

O OTLP é um padrão: trocar o Seq por outro coletor muda só o endpoint.
