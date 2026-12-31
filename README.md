# article-monitor

...

## Requirements

- .NET SDK 10 (pinned in `global.json`)
- Docker: SQL Server 2025 Express runs through Docker Compose, and the integration tests use Testcontainers.
- An Anthropic API key, for the term clouds with Claude Haiku 5.5. A local model through [Ollama](https://ollama.com/download) is the alternative ([ADR 0009](docs/adr/0009-provedores-do-llm.md)).
- [Ollama](https://ollama.com/download) with `embeddinggemma`, for the relevance ([ADR 0011](docs/adr/0011-embeddinggemma-local.md)). Without it the worker still collects and generates clouds, but scoring waits for it.
- For the bot, a Discord application with a bot user, from the [Developer Portal](https://discord.com/developers/applications), and a server to add it to. Use one application for development and another for production ([ADR 0002](docs/adr/0002-tres-processos-e-um-banco.md)).

## Setup

```bash
cp .env.example .env    # then set MSSQL_SA_PASSWORD and SEQ_ADMIN_PASSWORD
docker compose up -d    # SQL Server on 127.0.0.1:1433 and Seq on 127.0.0.1:5341, local only
dotnet tool restore     # dotnet-ef

dotnet user-secrets set "ConnectionStrings:ArticleMonitor" \
  "Server=localhost,1433;Database=ArticleMonitor;User Id=sa;Password=<MSSQL_SA_PASSWORD>;TrustServerCertificate=True" \
  --project src/ArticleMonitor.Worker
# The API shares the Worker's user-secrets; its key is shared with the API clients (32+ characters).
dotnet user-secrets set "Api:Key" "$(openssl rand -base64 32)" --project src/ArticleMonitor.Api

dotnet ef database update --project src/ArticleMonitor.Infrastructure --startup-project src/ArticleMonitor.Worker
ollama pull embeddinggemma

# The LLM key, for the worker and the live tests: paste it and press Enter (not echoed, not kept in the history).
read -rs KEY && dotnet user-secrets set "ANTHROPIC_API_KEY" "$KEY" --project src/ArticleMonitor.Worker; unset KEY
# Optional: the Discord webhook of the operations channel, where the worker posts its alerts (docs/discord.md).
read -rs URL && dotnet user-secrets set "Alerts:DiscordWebhookUrl" "$URL" --project src/ArticleMonitor.Worker; unset URL
# The Seq API key, with the Ingest permission only, created at http://localhost:5341 (docs/observability.md).
read -rs KEY && dotnet user-secrets set "OTEL_EXPORTER_OTLP_HEADERS" "X-Seq-ApiKey=$KEY" --project src/ArticleMonitor.Worker; unset KEY
```

For the bot, which shares the same user-secrets: invite it to the server with the `bot` and `applications.commands` scopes and the View Channels, Send Messages, Send Messages in Threads and Embed Links permissions (OAuth2 › URL Generator in the Developer Portal; the permissions are for the channels that receive articles), turn on Developer Mode in Discord and copy the server id with a right click on the server.

```bash
read -rs TOKEN && dotnet user-secrets set "Discord:Token" "$TOKEN" --project src/ArticleMonitor.Bot; unset TOKEN
dotnet user-secrets set "Discord:GuildId" "<server id>" --project src/ArticleMonitor.Bot
# The bot sends the API's own key.
dotnet user-secrets set "ArticleMonitorApi:Key" \
  "$(dotnet user-secrets list --project src/ArticleMonitor.Api | sed -n 's/^Api:Key = //p')" --project src/ArticleMonitor.Bot
```

Outside development, set the connection string with the `ConnectionStrings__ArticleMonitor` environment variable, the API key with `Api__Key`, the LLM key with `ANTHROPIC_API_KEY` and the alerts webhook, if any, with `Alerts__DiscordWebhookUrl`. The bot takes `Discord__Token`, `Discord__GuildId`, `ArticleMonitorApi__BaseUrl` (HTTPS, unless the API runs on the same machine) and `ArticleMonitorApi__Key`.

## How to test

```bash
dotnet test                                                                     # every suite
dotnet test --project tests/ArticleMonitor.UnitTests                            # one suite
dotnet test --project tests/ArticleMonitor.UnitTests --filter-class "*DiscoveryStopPolicyTests"
dotnet test --project tests/ArticleMonitor.UnitTests --filter-method "*Stops_at_known_articles*"
dotnet test --project tests/ArticleMonitor.LiveTests -- --explicit only         # against the real sites
```

| Suite | Covers | Needs |
| --- | --- | --- |
| `ArticleMonitor.UnitTests` | Domain rules, URL and score properties, architecture rules, use cases with fakes of the contracts, the text analyzer, robots.txt parsing, scheduler, the bot's formatting, buttons and API client | Nothing |
| `ArticleMonitor.Sources.Tests` | Each source module's discovery and extraction on synthetic fixtures, plus the contract tests every module inherits | Nothing |
| `ArticleMonitor.IntegrationTests` | Repositories (scores included), full collection cycles and the API (keywords and search) on SQL Server 2025 | Docker |
| `ArticleMonitor.LiveTests` | Each source module against the real site, through the real HTTP pipeline, the term cloud generator against a real LLM and the embedder against the local Ollama. Explicit: `dotnet test` skips them | Internet; `ANTHROPIC_API_KEY`, or `Llm__Provider` and `Llm__Model` set to another LLM; Ollama with `embeddinggemma` |

The integration tests start their own SQL Server container (Testcontainers) and create a fresh database per test; they never touch the Docker Compose database. The first run pulls the SQL Server image, which takes a few minutes.

Fixtures reproduce the structure of the real sites with made-up text, because article text is copyrighted ([docs/sources.md](docs/sources.md#fixtures)).

## How to run

### Worker

```bash
dotnet run --project src/ArticleMonitor.Worker
```

The worker collects at the times in `Collector:Schedule` (`appsettings.json`). When it starts and a scheduled time passed while it was off, it collects once right away. Every run is recorded in the `CollectionRuns` table: counters, why discovery stopped, a possible-gap flag and errors.

```bash
# Single quotes: $MSSQL_SA_PASSWORD only exists inside the container, which reads it from .env.
docker compose exec sqlserver bash -c '/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$MSSQL_SA_PASSWORD" \
  -d ArticleMonitor -Q "SELECT TOP 5 Id, [Trigger], Status, StopReason, PossibleGap, Added, Duplicates, Failures
  FROM CollectionRuns ORDER BY Id DESC"'
```

To check what was extracted, print the latest stored articles with their link and text, then compare them with the page in the browser. The text is compressed in the database, so plain SQL cannot show it.

```bash
dotnet run --project src/ArticleMonitor.Worker -- articles 5    # N from 1 to 50, default 5
```

The worker also scores every article for every keyword with a term cloud, new articles and the ones already stored: a lexical score by the terms ([docs/features/score-lexical.md](docs/features/score-lexical.md)), combined into the relevance with the similarity of their embeddings ([docs/features/relevancia.md](docs/features/relevancia.md)). The embedding model is in the `Embedding` section of `appsettings.json` and the weights of the relevance in `Relevance`.

Once a day, and when it starts, the worker applies the retention in the `Retention` section: articles lose their text and embedding after the window, a little later when relevant, and are removed after both graces ([docs/features/retencao.md](docs/features/retencao.md)).

To calibrate the relevance, print the latest articles for a keyword with their relevance, its parts and what matched where. The embeddings are made on the spot and nothing is stored. Configuration switches try other weights on the same articles:

```bash
dotnet run --project src/ArticleMonitor.Worker -- score 1 50    # keyword id; N from 1 to 500, default 50
dotnet run --project src/ArticleMonitor.Worker -- score 1 50 --Relevance:LexicalWeight=0.6 --Relevance:SimilarityHigh=0.45
```

```
Selic · 50 articles · rule v1176878771 · ollama/embeddinggemma@256 · lexical weight 0.5, similarity 0.12 to 0.5
 71%  #812 · Galípolo diz que percepção de risco explica juros altos
      lexical 60% · semantic 82% · lead: juros · body: Copom (2×), Banco Central
      https://g1.globo.com/...
  3%  #790 · ...  (not stored)
      lexical 3% · body: economia
```

### LLM

The worker generates the term cloud of each pending keyword with the LLM in the `Llm` section of `appsettings.json` ([docs/features/nuvem-de-termos.md](docs/features/nuvem-de-termos.md)): Claude Haiku 5.5 by default, chosen in the [model comparison](docs/adr/analyses/modelos-nuvem-de-termos.md).

To compare models, generate a cloud without storing it. Configuration switches pick the model, in the `--key=value` form:

```bash
dotnet run --project src/ArticleMonitor.Worker -- cloud "Inflação" "Preços ao consumidor"
dotnet run --project src/ArticleMonitor.Worker -- cloud "Inflação" --Llm:Provider=Ollama --Llm:Model=gemma3:4b
```

To run the worker with a local model, install Ollama on the machine (not in Docker, so it can use the GPU), `ollama pull` the model and set `Llm__Provider=Ollama` and `Llm__Model`. Check in the Ollama log (`journalctl -u ollama`) that it found the GPU; on a Radeon without ROCm support it uses Vulkan.

### API

```bash
dotnet run --project src/ArticleMonitor.Api    # http://localhost:5080
```

Every request carries the key in the `X-Api-Key` header. Routes, rules and responses are in [docs/features/palavras-chave.md](docs/features/palavras-chave.md), [docs/features/busca.md](docs/features/busca.md) and [docs/features/canais.md](docs/features/canais.md). In Development, the OpenAPI specification is at http://localhost:5080/openapi/v1.json, and http://localhost:5080/scalar shows it and calls the API; both open without the key, which the page asks for before a call.

```bash
KEY=$(dotnet user-secrets list --project src/ArticleMonitor.Api | sed -n 's/^Api:Key = //p')
curl -s -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' \
  -d '{"text":"Inflação","description":"Preços ao consumidor"}' http://localhost:5080/keywords
curl -s -H "X-Api-Key: $KEY" 'http://localhost:5080/keywords?limit=25'
curl -s -H "X-Api-Key: $KEY" 'http://localhost:5080/keywords?search=infla'         # by its start, ignoring accents
curl -s -H "X-Api-Key: $KEY" http://localhost:5080/keywords/1                       # with its term cloud
curl -s -H "X-Api-Key: $KEY" 'http://localhost:5080/keywords/1/articles?min=0.7'    # newest first; 409 without a cloud
curl -s -X POST -H "X-Api-Key: $KEY" http://localhost:5080/keywords/1/generation     # generate again: 202
curl -s -X DELETE -H "X-Api-Key: $KEY" http://localhost:5080/keywords/1
# Body over 16 KB: 413. The in-memory tests cannot check it, because the limit is Kestrel's.
python3 -c "print('{\"text\":\"x\",\"description\":\"' + 'a'*20000 + '\"}')" | curl -s -o /dev/null -w '%{http_code}\n' \
  -H "X-Api-Key: $KEY" -H 'Content-Type: application/json' --data-binary @- http://localhost:5080/keywords
```

### Bot

```bash
dotnet run --project src/ArticleMonitor.Bot    # needs the API running
```

The bot registers `/palavra`, `/buscar` and `/status` in the configured server when it connects; they show up at once. `/palavra` and `/status` are only for members who can manage the server, and `/buscar` for everyone. Every minute it also sends each linked channel its new articles. Commands, permissions and messages are in [docs/features/bot-discord.md](docs/features/bot-discord.md). Developer Portal, server setup, every command and what happens while the bot is off: [docs/discord.md](docs/discord.md).

To check it in the development server: `/palavra add` (twice, for the duplicate), `listar`, `nuvem` and `remover`; `/buscar` with and without `min` and its "Mais" button; a member without the permission does not see `/palavra`; with the API stopped, the bot says it did not answer. For the channels: `/palavra canal` on a channel the bot cannot write to (it names the missing permissions), then on one it can (the digest arrives within a minute, and `listar` shows the channel); delete that channel and `listar` shows it paused; `canal-remover` stops it. Channels and deliveries are in [docs/features/canais.md](docs/features/canais.md). For the operations channel: `/status` lists each source's latest run; with the webhook set, stop Ollama for about 8 minutes and the stall alert arrives in `#ops`, then the recovery once it is back ([docs/features/operacao.md](docs/features/operacao.md)).

### Logs

In Development the logs also go to Seq, at http://localhost:5341. Every log of a run carries its `RunId`, the `Id` in `CollectionRuns` ([docs/observability.md](docs/observability.md)).

## How to deploy

### Local services

The three processes run on the local machine as systemd user services, published by `deploy/systemd/deploy.sh`. Installing, updating and operating them: [deploy/systemd/README.md](deploy/systemd/README.md).

### Container images

Each process becomes an image through the SDK, without a Dockerfile: `article-monitor-worker`, `article-monitor-api` and `article-monitor-bot`, on the chiseled .NET base (no shell, non-root, with the ICU and the time zones the schedule needs). Without a registry, they go to the local Docker.

```bash
for project in Worker Api Bot; do
  dotnet publish "src/ArticleMonitor.$project" -c Release -t:PublishContainer
done
```

The images carry no configuration of their own: they run in `Production`, and the connection string, the keys and the endpoints come from environment variables, as in the systemd services. The API listens on port 8080 (`ASPNETCORE_HTTP_PORTS`). The worker's commands run the same way, e.g. `docker run --rm --network host --env-file <file> article-monitor-worker articles 1`.

### Migrations image

The EF Core migrations bundle, for the Azure migration job, is the one image with a [Dockerfile](deploy/migrate/Dockerfile): the SDK only containerizes projects. The bundle is built first and is the build context:

```bash
dotnet restore src/ArticleMonitor.Worker --runtime linux-x64
dotnet ef migrations bundle --project src/ArticleMonitor.Infrastructure --startup-project src/ArticleMonitor.Worker \
  --configuration Release --runtime linux-x64 --output artifacts/migrate/efbundle --force
docker build --file deploy/migrate/Dockerfile --tag article-monitor-migrate artifacts/migrate
```

It applies the pending migrations to the database in `ConnectionStrings__ArticleMonitor` and exits; on an up-to-date database it changes nothing.

### Azure

The Bicep of the Azure environment is in [deploy/azure/](deploy/azure/): `az bicep build --file deploy/azure/main.bicep` compiles and lints it. The workflows in [.github/workflows/](.github/workflows/) run the tests, publish the images and deploy. Creating, switching on and off and destroying the environment: [docs/azure.md](docs/azure.md).

## Architecture

Clean Architecture: inner layers define contracts, outer layers implement them.

```
src/
  ArticleMonitor.Domain/           Entities and pure rules: Source, Article, CanonicalUrl, CollectionRun, CollectionSchedule,
                                   Keyword, TermCloud, LexicalScorer, Embedding, RelevanceScorer
  ArticleMonitor.Application/      Use cases, discovery stop policy and contracts (ISourceModule, IArticleDiscoverer,
                                   IArticleContentExtractor, IPageFetcher, ITermCloudGenerator, ITextAnalyzer,
                                   ITextEmbedder, repositories)
  ArticleMonitor.Infrastructure/   EF Core + SQL Server persistence, the shared HTTP pipeline
                                   (resilience, per-host rate limit, robots.txt, response size limit), the LLM client
                                   (Ollama or Anthropic), the Ollama embedder, the Lucene text analyzer and telemetry
  ArticleMonitor.Sources/          Source modules, one folder each
    Common/                        Reusable building blocks (RSS discoverers, plain and paged; generic readability
                                   extractor)
    G1/                            G1 module (g1 and ge): definition (hosts, language, feeds) and G1-specific extractor
    BbcBrasil/, InfoMoney/         Modules with their own extractor (by stable attributes)
    OAntagonista/                  O Antagonista module, the generic extractor without the site's boilerplate
    BrasilDeFato/, AgenciaPublica/, MeioBit/, ManualDoUsuario/
                                   Modules read by the generic extractor
  ArticleMonitor.Worker/           Composition root, the scheduled collection, the term cloud generation, the
                                   embedding and the relevance scoring services
  ArticleMonitor.Contracts/        DTOs, the key header and the keyword limits, shared by the API and the bot
  ArticleMonitor.Api/              Composition root and HTTP endpoints: keywords, search, API key authentication
  ArticleMonitor.Bot/              Discord bot: /palavra, /buscar and /status, a client of the API through the contracts
tests/
  ArticleMonitor.UnitTests/        Domain and Application, using fakes of the contracts
  ArticleMonitor.Sources.Tests/    Contract tests every source module inherits (Contracts/), plus one folder per module
  ArticleMonitor.IntegrationTests/ Full collection cycle and the API against SQL Server (Testcontainers)
```

Dependency rule: `Domain ← Application ← Infrastructure, Sources ← Worker`, `Infrastructure, Contracts ← Api` and `Contracts ← Bot`. The Application layer never references I/O or site-specific code, the API never references the source modules, and the bot references nothing but the contracts ([ADR 0013](docs/adr/0013-bot-discord-net-e-contracts.md)).

### Adding a news source

Each source is an isolated module (a `Sources/<Name>` folder, namespace `ArticleMonitor.Sources.<Name>`) that implements `ISourceModule` and registers itself with one extension method (e.g. `AddG1Source()`) in the Worker. A new source needs:

1. A `Sources/<Name>` folder with its discoverer and extractor.
2. A `Sources.Tests/<Name>` folder with tests that inherit the contract tests from `Contracts/`.
3. One registration line in the Worker.

Existing modules and the core stay untouched, so their tests keep guarding what already works. Modules share one project so the number of projects does not grow with the sources; an architecture test, instead of the compiler, fails when a module uses another one. Robots.txt, rate limiting and resilience live in the shared HTTP pipeline, so no module can bypass them. Details in [docs/sources.md](docs/sources.md).

## Documentation

| Document | Content |
| --- | --- |
| [docs/requirements.md](docs/requirements.md) | What the system must do and why: scope, requirements with acceptance criteria, metrics and open decisions |
| [docs/adr/](docs/adr/README.md) | Architecture decisions, with the alternatives that were discarded |
| [docs/features/](docs/features/) | How each feature works: its business rules, step by step in execution order |
| [docs/domain.md](docs/domain.md) | Domain model shared by the features: entities, value objects and invariants |
| [docs/sources.md](docs/sources.md) | How to add a news source |
| [docs/integrations.md](docs/integrations.md) | External services: what each one does, its configuration and secrets, and how it fails |
| [docs/observability.md](docs/observability.md) | Logs: what they carry, where they go and how to search them |
| [docs/azure.md](docs/azure.md) | The Azure environment: creating it from nothing, switching it on and off, destroying it |
| [docs/test.md](docs/test.md) | Test strategy and what each suite protects |
