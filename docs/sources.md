# Fontes de notícias

Cada fonte é um módulo na pasta `src/ArticleMonitor.Sources/<Nome>` (namespace `ArticleMonitor.Sources.<Nome>`) que implementa `ISourceModule`. O módulo responde só a duas perguntas: como listar os artigos da fonte e como ler o texto de um artigo.

Todo o resto é do núcleo e vale igual para todas as fontes:
- agenda e recuperação ao iniciar;
- deduplicação e regra de parada;
- fallback de extração;
- persistência e registro das execuções;
- robots.txt, rate limit por host, resiliência e limite de tamanho das respostas.

## O contrato

| Peça | Responsabilidade | Regras |
| --- | --- | --- |
| `SourceDefinition` | Chave, nome, idioma e hosts permitidos | A chave identifica a fonte no banco e não deve mudar. Links fora dos hosts são descartados. |
| `IArticleDiscoverer` | Listar os artigos | Só artigos: o que a fonte lista mas não é matéria (cobertura ao vivo, por exemplo) fica de fora. Do mais novo para o mais antigo, considerando todas as listagens da fonte. Páginas buscadas sob demanda: quando o núcleo para de enumerar, nenhuma requisição a mais é feita. Falhas vão para `DiscoveryContext.ReportFailure`, sem exceção. Estado próprio (ETags, cursores) vai para `DiscoveryContext.SaveState`. Requisições só pelo `HttpClient` `CollectorHttp.ClientName`. |
| `IArticleContentExtractor` | Ler o texto da página | Função pura. Layout desconhecido devolve `ExtractionResult.Failed`, sem exceção. Parágrafos separados por linha em branco. O canonical da página é opcional. |

O núcleo só persiste o estado da descoberta quando a execução termina. Uma execução interrompida nunca faz a fonte pular artigos.

Um módulo usa só o próprio código e os blocos de `Common/`, nunca outro módulo. Como todas as fontes ficam no mesmo projeto, para o número de projetos não crescer com elas, quem garante isso é o `SourceIsolationTests`, e não o compilador.

Blocos prontos em `Common/` (namespace `ArticleMonitor.Sources.Common`):
- `RssDiscoverer`: RSS/Atom com GET condicional (ETag/If-Modified-Since). Um feed com falha não interrompe os outros. Recebe um filtro opcional, com o qual o módulo deixa de fora os itens do feed que não são artigos.
- `PagedRssDiscoverer`: para um feed que guarda só os itens mais recentes, menos do que se publica entre duas coletas, e pagina o resto com `?paged=N` (WordPress). Lê um feed, página por página, e só pede a próxima quando o núcleo pede mais itens, então a regra de parada decide até onde ir. Só a primeira página vai com GET condicional: se ela não mudou, nada é novo. O fim do feed é um 404, uma página sem item novo ou o teto de páginas. Se uma página depois da primeira falhar, o estado anterior é mantido, para a próxima execução ler tudo de novo. Aceita o mesmo filtro do `RssDiscoverer`.
- `HtmlText`: normalização de texto e leitura do canonical.
- `ReadabilityExtractor`: o fallback genérico. O núcleo o aplica sozinho quando o extrator do módulo não traz texto suficiente; o módulo não precisa chamá-lo. Quando o genérico já lê as páginas da fonte sem boilerplate, o módulo o usa como o próprio extrator, em vez de escrever um. Também serve de base para um extrator que só tira o boilerplate do texto, quando o HTML da fonte não tem marcação estável (classes CSS geradas a cada deploy, por exemplo).

## Passo a passo (exemplo: CNN Brasil)

> **Sugestão:** antes de começar, vale ler os termos de uso do site, do feed ou da API. Para este projeto, costumam importar o armazenamento do texto, a análise automatizada (score e embeddings), o acesso automatizado e a exibição de título e trecho. Isso ajuda a escolher a fonte e não é um requisito para adicioná-la.

1. Criar a pasta `src/ArticleMonitor.Sources/CnnBrasil`, com namespace `ArticleMonitor.Sources.CnnBrasil`.
2. Implementar `CnnBrasilSourceModule : ISourceModule`. Se a fonte tiver RSS, usar o `RssDiscoverer`, ou o `PagedRssDiscoverer` se o feed não cobrir o intervalo entre duas coletas; senão, escrever um discoverer paginado que siga o contrato. Escrever um extrator específico só se o genérico não bastar.
3. Criar a extensão `AddCnnBrasilSource()`, com `services.AddSingleton<ISourceModule, CnnBrasilSourceModule>()`, e chamá-la no `Program.cs` do Worker.
4. Criar a pasta `tests/ArticleMonitor.Sources.Tests/CnnBrasil`, com as fixtures em `CnnBrasil/Fixtures`, classes que herdam `ArticleDiscovererContractTests` (ou `RssSourceDiscoveryTests`, para quem usa o `RssDiscoverer`, e `PagedRssSourceDiscoveryTests`, para quem usa o `PagedRssDiscoverer`) e `ArticleContentExtractorContractTests` (se o extrator for próprio), e os testes específicos da fonte.
5. Registrar o módulo no `LiveSources` (`.AddCnnBrasilSource()`) e acrescentar em `tests/ArticleMonitor.LiveTests/SourcesLiveTests.cs` a classe `CnnBrasilLiveTests`, que herda `SourceLiveTests` e declara os feeds e os hosts: cada listagem responde com artigos válidos, e o extrator do módulo lê os artigos mais recentes de cada host. Um feed paginado também entra no `PagedFeedsLiveTests`.
6. Rodar `dotnet test` e os testes ao vivo ([test.md](test.md#articlemonitorlivetests)).

Ao iniciar, o Worker cria a linha da fonte nova no banco e copia para ela o nome do `SourceDefinition`, que é o que o Discord mostra. Não precisa de migration, e renomear a fonte é só mudar o nome no módulo.

## Fixtures

As fixtures são sintéticas: reproduzem a estrutura real do site (HTML, XML) com texto próprio. O texto das matérias tem direitos autorais e não deve ser versionado.

Antes de escrever as fixtures, valide o discoverer e o extrator contra o site real com os testes ao vivo. Eles conferem a estrutura sem gravar o texto em lugar nenhum.

## Desativar uma fonte

- **Pausa**: `IsEnabled = 0` na tabela `Sources`. A fonte para de ser coletada, mas o histórico fica: o `/status` a mostra como desabilitada, e os artigos dela seguem nas buscas e nas entregas até a [retenção](features/retencao.md) apagá-los.
- **Remoção do código**: tirar o registro do módulo no Worker. A linha no banco continua, e o Worker avisa no log, a cada checagem da agenda (uma por minuto), que a fonte não tem módulo. Pausar a fonte cala o aviso; removê-la do banco também.
- **Remoção completa**: depois de tirar o módulo, apagar a fonte e tudo o que ela coletou, com o worker parado. Artigos e execuções apontam para a fonte com `Restrict`, então saem antes dela; scores e embeddings saem com os artigos, em cascata. A posição de entrega dos canais é só um id de artigo, sem foreign key, e não quebra.

  ```bash
  docker compose exec -T sqlserver bash -c '/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$MSSQL_SA_PASSWORD" -d ArticleMonitor -b' <<'SQL'
  BEGIN TRANSACTION;
  DECLARE @id int = (SELECT Id FROM Sources WHERE [Key] = '<chave-da-fonte>');
  DELETE FROM Articles WHERE SourceId = @id;
  DELETE FROM CollectionRuns WHERE SourceId = @id;
  DELETE FROM Sources WHERE Id = @id;
  COMMIT;
  GO
  SQL
  ```

  Com `-b`, um erro interrompe o lote antes do `COMMIT`, e a transação é desfeita ao fechar a conexão: ou sai tudo, ou nada.

O `$MSSQL_SA_PASSWORD` só existe dentro do container (vem do `.env` pelo compose), por isso o comando roda num `bash -c` com aspas simples: assim a variável é expandida lá dentro, e não no terminal, onde estaria vazia.
