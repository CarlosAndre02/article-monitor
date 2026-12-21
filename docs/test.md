# Testes

Um teste existe para reduzir um risco específico. Antes de escrever um, vale perguntar: **que erro ele pegaria, e qual é o teste mais barato capaz de pegá-lo?**

Os comandos para rodar as suítes estão em [How to test](../README.md#how-to-test).

## Como escolher

Quanto mais do sistema real um teste exercita, mais confiança ele dá, e mais lento, caro e instável ele fica. Por isso a distribuição costuma ter a forma de uma pirâmide:

```
        /\        E2E: poucos, cobrem os fluxos críticos
       /  \
      /----\      Integração: as fronteiras com banco, rede e arquivos
     /      \
    /--------\    Unitários: muitos, cobrem regras e casos de borda
```

Cada regra deve ser testada no nível mais baixo que consiga provar que ela funciona. Os casos de borda da regra de parada cabem em testes unitários de milissegundos. Já a garantia de que o banco rejeita um artigo duplicado só pode ser provada com o banco real.

## Os principais tipos

### Unitário

Verifica **uma unidade de comportamento isolada** do mundo externo: sem banco, rede, disco ou relógio real. A unidade não precisa ser uma única classe. O que importa é o teste ser rápido, determinístico e apontar exatamente o que quebrou.

```csharp
[Fact]
public void Never_goes_back_further_than_the_retention_window()
{
    var source = SourceWithWatermark(Now.AddDays(-100));

    var policy = DiscoveryStopPolicy.For(source, new CollectionOptions(), TimeSpan.FromDays(14), Now);

    Assert.Equal(Now.AddDays(-14), policy.LowerBound);
}
```

O formato é **Arrange, Act, Assert**: prepara o cenário, executa uma ação e confere o resultado. Dependências externas são trocadas por **fakes**, implementações simples dos contratos, como um repositório em memória. É a Clean Architecture que torna isso possível: a Application só conhece interfaces.

- **Use para:** regras de negócio, cálculos, parsers, validações e casos de borda.
- **Não prova:** que as peças funcionam juntas, nem que o fake se comporta como a dependência real.
- **Cuidado:** teste o resultado observável, não os detalhes internos. Um teste que quebra em toda refatoração, mesmo com o comportamento intacto, atrapalha mais do que protege.

### Integração

Verifica se o seu código **funciona com uma dependência real**: banco, fila, sistema de arquivos. Aqui o SQL Server é real, iniciado em um container pelo Testcontainers.

```csharp
[Fact]
public async Task Concurrent_inserts_of_the_same_article_store_it_once()
{
    await using var app = await TestApplication.StartAsync(sql, Ct);
    var sourceId = await RegisterSourceAsync(app);

    var results = await Task.WhenAll(
        app.WithDbAsync(db => new ArticleRepository(db).TryAddAsync(NewArticle(sourceId, "a"), Ct)),
        app.WithDbAsync(db => new ArticleRepository(db).TryAddAsync(NewArticle(sourceId, "a"), Ct)));

    Assert.Equal([AddArticleResult.Added, AddArticleResult.Duplicate], results.Order());
    Assert.Equal(1, await app.WithDbAsync(db => db.Articles.CountAsync(Ct)));
}
```

Um fake não conseguiria provar esse caso, porque a garantia depende do índice único e do erro de chave duplicada que só o SQL Server produz.

- **Use para:** queries, migrations, transações, concorrência e configuração do ORM.
- **Não prova:** que o sistema inteiro funciona contra os serviços externos reais.
- **Cuidado:** cada teste precisa do próprio estado. Testes que compartilham dados passam ou falham conforme a ordem de execução.

### End-to-end (E2E)

Exercita **um fluxo completo, como em produção**, de fora para dentro e com o mínimo de simulação. Neste projeto, é o worker real baixando o G1 real, extraindo o texto e gravando no SQL Server.

A diferença para a integração está no que é real. O teste `A_catch_up_cycle_stores_articles_and_records_the_run` percorre quase todo o ciclo, mas a fonte e as páginas são falsas, então ele continua sendo de integração. Ele nunca perceberia que o G1 mudou o HTML. Um E2E perceberia.

- **Use para:** poucos fluxos críticos, aqueles cuja falha faz o produto deixar de cumprir seu propósito.
- **Não serve para:** cobrir casos de borda. Quando falha, a causa pode estar em qualquer camada.
- **Cuidado:** E2E tende a ser **flaky** (falha sem que o código tenha mudado) por causa de rede, dados e serviços de terceiros. Um teste que falha à toa logo passa a ser ignorado.

### Smoke

Uma checagem **rápida e superficial** que responde: o sistema está de pé? O nome vem da eletrônica: liga-se o aparelho e vê se sai fumaça.

Roda logo após um build ou deploy, antes de qualquer verificação mais cara. Neste projeto, um smoke seria: o worker sobe, conecta no banco, encontra o schema esperado e registra uma execução sem erro.

| | Smoke | E2E |
| --- | --- | --- |
| Pergunta | Está funcionando o suficiente para continuar? | O fluxo está correto? |
| Profundidade | Só o caminho principal | Regras e resultados do fluxo |
| Duração | Segundos | Minutos |
| Se falhar | Interrompe o deploy ou faz rollback | Investiga o fluxo |

### Regressão

Garante que **o que já funcionava continua funcionando**. Regressão não é um nível como unitário ou E2E, e sim um **propósito**: qualquer teste da suíte protege contra regressões a cada execução.

O uso mais valioso é o **teste de regressão de um bug**:

1. Escreva um teste que reproduz o bug e veja-o **falhar**.
2. Corrija o código e veja-o passar.
3. Mantenha o teste para sempre.

O passo 1 é o mais importante. Um teste escrito depois da correção, sem nunca ter falhado, pode estar passando por outro motivo. O teste deve ficar no nível mais baixo que reproduza o bug e descrever a regra, não o incidente: `Leaves_out_boilerplate_related_links_and_page_chrome` diz mais do que `Fix_bug_123`.

### Mutação

Os outros tipos testam o código. A mutação **testa os testes**.

A ferramenta (no .NET, o Stryker.NET) faz pequenas alterações no código, cada uma gerando um **mutante**, e roda a suíte para cada um:

- **Mutante morto:** algum teste falhou, então a mudança foi percebida.
- **Mutante sobrevivente:** todos os testes passaram, então aquele comportamento pode quebrar sem ninguém notar.

```diff
- if (_knownStreak >= _knownStreakToStop) return StopWith(StopReason.ReachedKnownItems);
+ if (_knownStreak >  _knownStreakToStop) return StopWith(StopReason.ReachedKnownItems);
```

Esse mutante morre em `Stops_after_a_streak_of_known_articles`, porque a coleta passaria a parar um artigo depois do esperado.

Um sobrevivente mostra exatamente qual teste falta. Apagar a linha `_knownStreak = 0` só é detectado por `Known_articles_only_count_when_consecutive`. Sem um caso com conhecidos intercalados com novos, nada provaria que a sequência precisa ser **consecutiva**.

A mutação também expõe o limite da **cobertura de código**. Cobertura diz que a linha foi executada, não que algum teste conferiu o resultado. Uma linha pode ter 100% de cobertura e nenhuma verificação real.

- **Use para:** o núcleo de regras, onde um erro sutil custa caro.
- **Não use em:** todo commit ou no projeto inteiro, porque a suíte roda uma vez por mutante.
- **Cuidado:** alguns mutantes são **equivalentes**: mudam o código sem mudar o comportamento e nunca morrerão. Por isso a meta não é 100%.

Para rodar em uma camada:

```bash
dotnet tool install --global dotnet-stryker
cd tests/ArticleMonitor.UnitTests
dotnet stryker --test-runner mtp --project ArticleMonitor.Domain.csproj --output /tmp/stryker-domain
```

- `--test-runner mtp` é obrigatório: com o runner padrão, a captura de cobertura falha no xUnit v3 e o score sai perto de 0%, sem refletir os testes.
- O Stryker só considera a suíte em que foi executado. Um mutante coberto apenas pela integração aparece como sobrevivente ou sem cobertura na suíte unitária.
- Sobreviventes em guardas de nulo e mensagens de log raramente merecem teste. Priorize condições, limites e chamadas que mudam estado.

## Outros tipos úteis

### Por escopo

- **Contrato:** verifica se quem implementa uma interface cumpre as regras dela. Permite trocar ou adicionar implementações com segurança.
- **Componente:** testa um serviço inteiro com suas dependências externas simuladas. Fica entre a integração e o E2E.
- **Aceitação:** verifica um requisito do ponto de vista de quem usa, muitas vezes escrito junto com a pessoa que definiu o requisito.

### Por técnica

- **Snapshot (golden):** compara a saída com um resultado aprovado. Útil para saídas longas, como o texto extraído de uma página.
- **Property-based:** gera centenas de entradas e verifica uma propriedade que vale para todas, como "normalizar uma URL duas vezes dá o mesmo resultado que normalizar uma".
- **Fuzz:** envia entradas aleatórias ou malformadas para encontrar travamentos. Indicado para parsers de dados externos.
- **Arquitetura:** falha quando uma regra estrutural é violada, como a Application referenciar a Infrastructure.

### Por atributo de qualidade

- **Benchmark:** mede tempo e memória de um trecho de código, para comparar alternativas.
- **Carga:** mede o comportamento no volume esperado.
- **Estresse:** aumenta a carga até quebrar, para descobrir o limite e como o sistema se recupera.
- **Soak:** mantém o sistema rodando por horas ou dias, para achar vazamentos de memória e degradação.
- **Caos e resiliência:** derruba ou atrasa dependências de propósito, para verificar retries, timeouts e fallback.
- **Segurança:** análise do código (SAST), da aplicação em execução (DAST) e de vulnerabilidades em dependências (SCA).
- **Migração:** verifica se o schema evolui sem perder dados existentes.
- **Visual e acessibilidade:** detectam quebras de layout e barreiras de uso. Só fazem sentido com interface gráfica.
- **Monitoramento sintético:** executa um fluxo em produção de forma contínua e alerta quando ele falha.

## Testes do projeto

### Princípios

- **Tempo controlado:** tudo que depende de horário recebe `TimeProvider`, e os testes usam `FakeTimeProvider`. Assim, "a máquina dormiu por 16 horas" vira uma linha de código.
- **Fakes dos contratos:** os testes da Application não usam biblioteca de mock. Os fakes ficam em [Fakes.cs](../tests/ArticleMonitor.UnitTests/Application/Fakes.cs).
- **Fixtures sintéticas:** reproduzem a estrutura real dos sites com texto próprio, porque o texto das matérias tem direitos autorais ([detalhes](sources.md#fixtures)).
- **Banco isolado:** um container SQL Server por execução e um banco novo por teste, com as migrations reais aplicadas. O banco do Docker Compose nunca é tocado.
- **Sites reais só quando pedidos:** os testes que acessam os portais de notícias ficam em `ArticleMonitor.LiveTests` e são `Explicit`. O `dotnet test` os pula, então nenhum teste da suíte normal falha porque um site saiu do ar.

### `ArticleMonitor.UnitTests`

| Classe | O que protege |
| --- | --- |
| `CanonicalUrlTests` | Normalização de URL, rejeição de URLs inválidas, mesmo hash para links do mesmo artigo e verificação do host da fonte |
| `CanonicalUrlPropertyTests` | **Property-based** (CsCheck): para URLs geradas, normalizar é idempotente, e parâmetros de rastreamento, ordem da query, caixa do host, fragmento e espaços não mudam a identidade |
| `DependencyRuleTests` | **Arquitetura**: cada camada só referencia as permitidas, o Domain e o Contracts só usam a biblioteca base, a Application não usa rede, banco ou biblioteca de site, a API não referencia os módulos de fonte, e o bot só referencia o Contracts. Novos projetos entram na verificação sem alterar o teste |
| `SourceIsolationTests` | **Arquitetura** (ArchUnitNET): os módulos de fonte dividem um projeto, então o compilador não os separa. Lendo as dependências do código compilado, inclusive dentro dos métodos, garante que um módulo só usa a si mesmo e o `Common`, e que o `Common` não usa nenhum módulo |
| `SourceTests` | A marca d'água só avança, uma execução com falha não altera a fonte, nome obrigatório, aparado e com limite, e chaves são normalizadas e validadas |
| `KeywordTextTests` | Limpeza do texto digitado (invisíveis, espaços, acentos compostos), limites de tamanho, mesma identidade sem caixa e acento, busca dobrada como a chave, e, **property-based**, que normalizar duas vezes dá a mesma palavra e que o começo de uma palavra busca o começo da sua chave |
| `KeywordLimitsTests` | Os limites do Contracts, que o bot usa antes de enviar, são os do Domain |
| `ChannelLimitsTests` | O tamanho do resumo que o bot anuncia é o da Application |
| `KeywordChannelTests` | Ligação começa no artigo mais recente com o resumo a enviar, e recusa canal 0, limiar fora de 0 a 1 e artigo negativo; resumo devido só com a palavra pontuada até o começo, e registrado uma vez; novos só depois do resumo, mesmo com o score reiniciado; posição de entrega que nunca volta; pausa sem nada devido; ligar no mesmo canal retoma e mantém o enviado, em outro recomeça com resumo; ligação inválida não muda nada |
| `KeywordTests` | Palavra nasce `Pending`; descrição em branco equivale a nenhuma, é limpa e tem limite; o cursor do score só avança, só numa palavra `Ready`, e volta a 0 ao reiniciar; só uma palavra `Ready` recebe o embedding |
| `LexicalScorerTests` | A regra do score com os exemplos documentados: posição, frequência, termos distintos, piso da própria palavra, negativos só no título e no lead, termos de várias palavras, artigos `LeadOnly`, sem lead e só com título. **Property-based**: o score fica entre 0 e 1, e uma ocorrência a mais nunca o reduz |
| `EmbeddingTests` | Vetor com exatamente 256 valores finitos e não nulos, normalizado na criação, e similaridade entre −1 e 1 |
| `EmbeddingQueryTests` | Texto do embedding da palavra: com e sem descrição, os 8 positivos de maior peso e nenhum negativo |
| `RelevanceScorerTests` | A fórmula com os exemplos do spike, o corte da similaridade, o piso de título e o arredondamento. **Property-based**: a relevância fica entre 0 e 1 e nunca cai quando a similaridade sobe |
| `RelevanceWeightsTests` | Faixas dos parâmetros e `SimilarityLow` menor que `SimilarityHigh` |
| `LuceneTextAnalyzerTests` | Flexão, caixa e acento dão o mesmo token, inclusive a ordem stemmer → acentos; nenhum match dentro de outra palavra; stopwords mantidas; texto sem palavras; idioma sem stemmer |
| `RelevanceScoringTests` | Caso de uso com o analisador real: explicação por campo com as partes da relevância, palavras sem nuvem ou sem embedding nunca pontuadas, lote que para no primeiro artigo sem embedding, embedding de outro modelo ignorado, artigos `LeadOnly` e sem lead, retroativo nos artigos já gravados, cada artigo analisado uma vez para várias palavras, palavra nova sem repontuar as em dia, assentamento sem pular `Id`, reprocessamento quando a regra ou a configuração muda, piso de gravação, lote descartado refeito e log da passada |
| `ArticleExcerptTests` | Trecho do lead: sem lead, lead curto inteiro, corte no último espaço com reticências, corte no limite sem espaço e sem partir um caractere. **Property-based**: o trecho é o começo do lead e nunca passa do limite |
| `RelevantArticleSearchTests` | Palavra inexistente ou sem nuvem não consulta os artigos; limiar pedido ou o padrão; limiar fora da faixa é bug de quem chama |
| `ScoringRuleTests` | A versão da regra muda com cada parâmetro, o modelo e `LexicalScorer.Version`, e é a mesma em qualquer processo |
| `EmbeddingGenerationTests` | Artigo com título e sem lead e palavra sem descrição embutidos e gravados; só palavras `Ready` sem embedding do modelo; lotes em ordem e dentro do assentamento; log com o tempo de cada lote e de cada palavra; falha do modelo que não grava nada, registra o motivo e não pula nada; gravação descartada por corrida |
| `EmbeddingPromptTests` | Formato do texto do artigo e da palavra para o embeddinggemma, com o título no lugar do lead ausente |
| `OllamaTextEmbedderTests` | Vetores cortados em 256 dimensões, na ordem pedida; quantidade errada, vetor curto, NaN ou zero como resposta inválida; servidor fora, modelo recusado, timeout próprio e do cliente HTTP, cada um com seu motivo; parada de quem chama não é falha |
| `CollectionRunTests` | Ciclo de vida da execução: status final, duração só depois de fechada, contadores, resumo de erros truncado, impossibilidade de fechar duas vezes, conteúdo degradado julgado só no `Finish` pelo limite da regra, e quando a execução precisa de atenção |
| `CollectionScheduleTests` | Próximo e último horário, fuso configurado, virada de dia, execução iniciada exatamente no horário, e vários horários perdidos resultando em uma só coleta |
| `RetentionPolicyTests` | Os três cortes somando as folgas depois da janela, folgas zeradas e recusa de janela, folga ou limiar fora da faixa |
| `ArticleRetentionTests` | Cortes da política passados ao repositório; só os artigos que todas as palavras `Ready` pontuaram são julgados, e uma palavra com regra antiga segura todos; lotes até um vir incompleto; compactação só depois de expirar |
| `RetentionWorkerTests` | Passada ao iniciar e uma por dia, nova tentativa na verificação seguinte, um alerta na 3ª falha seguida, contagem zerada por um sucesso e parada sem erro |
| `DatabaseSizeWorkerTests` | Espaço alocado e usado dos arquivos de dados e de log gravados na métrica com as tags; leitura que falha registra um Warning e não grava medida |
| `DiscoveryStopPolicyTests` | Limite de data, sequência de conhecidos (só os cobertos por execuções concluídas), teto de itens, artigos sem data e detecção de possível lacuna |
| `ArticleContentReaderTests` | Ordem dos extratores: módulo, fallback genérico e falha, incluindo extrator que lança exceção, e aviso de extração lenta |
| `CollectSourceTests` | Caso de uso completo com fakes: escopo de log com fonte e execução, duração no log de fim, duplicatas entre feeds, links de outro host, página com erro, página redirecionada para fora da fonte, robots, falha de um feed, execução interrompida, erro inesperado, fim da leitura da listagem ao parar, coleta do que uma execução não concluída deixou para trás, preservação da marca d'água e emissão do alerta de conteúdo degradado; um alerta de operação por execução com falha, lacuna ou conteúdo degradado, nenhum em sucesso ou interrupção |
| `CollectorHttpPipelineTests` | Pipeline HTTP real, só com a rede trocada por um stub: redirecionamento passando de novo pelo pipeline (incluindo o robots.txt do destino) e informando a URL final, recusa de HTTP simples, limite de saltos, limite de tamanho da página de artigo e circuit breaker separado por host |
| `PublicNetworkConnectorTests` | Faixas de endereço recusadas (loopback, redes privadas, link-local, metadados de nuvem, IPv6 local, prefixos IPv6 que embutem IPv4) e nenhuma conexão com a própria máquina |
| `RobotsTxtPolicyTests` | Interpretação do `robots.txt`: regra mais longa vence, `Allow` vence empate, grupos por user-agent e comentários |
| `PersistenceRegistrationTests` | O retry do banco (`ExecutionStrategyRetrying`) sai como Warning, para passar pelo filtro do EF Core |
| `TelemetryTests` | Nas duas cópias (Infrastructure e Bot): métricas exportadas quando há coletor configurado, e nenhuma sem ele |
| `CollectionSchedulerTests` | Recuperação ao iniciar, espera pelo próximo horário, máquina suspensa e nova tentativa quando o banco não está pronto |
| `ArticlesCommandTests` | Comando `articles`: limites de N, saída com link e texto, e remoção de sequências de escape e controles bidi vindos das fontes |
| `ScoreCommandTests` | Comando `score`: argumentos e parâmetros de configuração, cabeçalho com a regra, relevância com as partes e explicação por campo, ordem da maior relevância, marca dos não gravados e remoção de escapes e controles bidi do título |
| `ScoringWorkerTests` | Uma passada do score a cada verificação, e nova tentativa depois de uma falha |
| `DiscordTextTests` | Markdown, menções e links mascarados escapados; controles, bidi e largura zero removidos; texto numa linha; corte com reticências sem partir um escape; texto puro (`Plain`) sem escapes. **Property-based**: nunca passa do limite nem sobra caractere invisível, surrogate solto ou barra que escape o que vem depois |
| `SearchResultFormatterTests` | Explicação por campo em português, com o campo em negrito, os termos escapados (sem fechar o negrito) e o corte no limite; embed com título escapado, link, trecho e relevância com as partes; fonte no rodapé sem escape (regressão: `bbc\-brasil`); link que não é http(s) deixado de fora; botão "Mais" com o limiar aplicado; página vazia; 5 resultados com os textos mais longos dentro dos limites do Discord |
| `KeywordFormatterTests` | Lista com id, estado e canal (limiar ou motivo da pausa) e botão da próxima página; lista cheia com os textos mais longos dentro do limite do embed; nuvem por categoria com os pesos; falha com o motivo e o botão "Gerar agora"; nuvem máxima dentro do limite do embed; escolha do autocomplete com o estado e até 100 caracteres |
| `CustomIdsTests` | O botão da busca lê de volta o que escreveu, dentro de 100 caracteres, e recusa formatos inválidos; ids de palavra só positivos |
| `DeliveryFormatterTests` | Cabeçalho do resumo e dos novos, só na primeira mensagem; 5 artigos por mensagem, na ordem; entrega vazia não envia nada; 10 artigos com os textos mais longos dentro dos limites do Discord |
| `ChannelAccessTests` | Permissões que faltam com os nomes do Discord, e a de enviar em tópicos numa thread; recusas do Discord que pausam o canal e as que só são tentadas de novo |
| `ChannelDeliveryRunTests` | O enviado é confirmado até o último artigo; resumo vazio confirmado sem mensagem; canal inalcançável pausado com o motivo, sem confirmar; envio que falhou fica para a próxima passada; API fora do ar não envia nada |
| `ArticleMonitorApiClientTests` | Cada status vira um resultado; ligação de canal com `PUT` na rota da palavra e id de 64 bits; campos recusados lidos do ProblemDetails; rede, corpo fora do contrato e prazo vencido como indisponível; parâmetros na cultura invariante e escapados; chave e endereço base da configuração; cadastro sem nova tentativa; só HTTPS ou a própria máquina levam a chave; o status lido da sua rota |
| `CommandModulesTests` | Os módulos como a Discord.Net os lê, sem conectar: os comandos `/palavra` (com `canal` e `canal-remover`), `/buscar` e `/status`, `/palavra` e `/status` restritos a quem gerencia o servidor, e um handler para cada botão |
| `EmbeddingWorkerTests` | Espera que dobra a cada falha seguida até o teto, `Error` a partir da 5ª, um alerta na 5ª e outro na volta, volta ao intervalo normal depois de um sucesso, exceção inesperada que não derruba o worker e parada sem erro |
| `TermCloudGenerationTests` | Geração das palavras devidas, tentativa gravada antes do LLM, espera depois de cada falha, palavra `Failed` após a última tentativa com um alerta, e tentativas sem resultado que falham a palavra sem chamar o LLM |
| `OpsAlertMessageTests` | Texto de cada alerta em português, com os contadores que passam de zero e onde estão os logs; palavra escapada numa linha; a maior mensagem dentro dos 2.000 caracteres do Discord |
| `DiscordWebhookAlertsTests` | `POST` no webhook com `allowed_mentions` vazio; recusa, falha de rede e desligamento registrados sem exceção e sem a URL ou o token no log; sem webhook, nada é enviado; só um webhook HTTPS do Discord é aceito na configuração |
| `StatusFormatterTests` | Uma linha por fonte com o estado, o horário relativo, os novos, lacuna e degradação; fonte nunca coletada ou desabilitada; palavras por estado e embedding pendente; fontes demais dentro do limite do embed |

Os módulos de comando do bot e o envio pelo Discord (`DiscordChannelPublisher`) não têm teste automático: dependem do contexto de uma interação ou de uma conexão com o Discord. Por isso ficam finos, e o que eles usam (formatação, limpeza, botões, permissões, cliente da API e o ciclo de entrega) é testado acima. O fluxo no Discord é conferido à mão, num servidor de desenvolvimento ([README](../README.md#bot)).

### `ArticleMonitor.Sources.Tests`

Uma pasta por módulo de fonte, com suas fixtures, mais a pasta `Contracts/`.

#### `Contracts/`

Testes de **contrato** que todo módulo de fonte herda. Não rodam sozinhos: cada módulo fornece sua implementação e suas fixtures.

| Classe | Regras exigidas de toda fonte |
| --- | --- |
| `ArticleDiscovererContractTests` | URLs absolutas e títulos preenchidos, ordem do mais novo para o mais antigo, nenhuma requisição depois que o consumidor para, falhas reportadas sem exceção |
| `ArticleContentExtractorContractTests` | Extrai texto de uma página de artigo e devolve falha, sem exceção, para páginas sem artigo |

É isso que permite adicionar uma fonte sem revisar o núcleo: se o módulo passa no contrato, a regra de parada e o restante da coleta funcionam com ele.

Utilitários da raiz do projeto: `SourceFixtures` lê as fixtures da pasta de cada módulo, `RssSourceDiscoveryTests` herda o contrato do discoverer e serve cada feed de um módulo que usa o `RssDiscoverer` pela fixture com o nome do último segmento da URL (`…/feed/` → `feed.xml`), e `PagedRssSourceDiscoveryTests` faz o mesmo para o `PagedRssDiscoverer`, com a página N em `feed-N.xml` e 404 depois da última.

#### `Common/`

| Classe | O que protege |
| --- | --- |
| `PagedRssDiscovererTests` | Herda o contrato. Lê página por página até o 404, sem repetir o item empurrado para a página seguinte; só pede uma página quando o consumidor quer mais; primeira página sem mudança (304) encerra sem itens e mantém o estado; os validadores da primeira página ficam salvos mesmo se o consumidor parar no primeiro item; uma página seguinte com falha é reportada e mantém o estado anterior; site que ignora o número da página encerra; teto de páginas; segue além de uma página toda filtrada; número da página somado a uma URL com query |

#### `G1/`

Herda os testes de contrato e adiciona o que é específico do G1.

| Classe | O que protege |
| --- | --- |
| `G1DiscoveryTests` | Leitura dos feeds de seção do g1 e do ge (futebol e combate), páginas ao vivo e páginas de jogo do ge deixadas de fora (e mantidas as matérias com "ao-vivo" só no nome do arquivo), datas com offset `-0000`, lead em `atom:subtitle`, GET condicional com ETag e preservação do ETag de um feed que falhou |
| `G1ArticleExtractorTests` | Ordem de parágrafos, intertítulos, listas e citações, remoção de boilerplate, URL canônica e falha em layout desconhecido, que aciona o extrator genérico |
| `G1SourceModuleTests` | Definição do módulo: chave, idioma, hosts (g1 e ge) e feeds |

#### Demais módulos

Cada pasta (`BbcBrasil/`, `BrasilDeFato/`, `AgenciaPublica/`, `MeioBit/`, `ManualDoUsuario/`, `InfoMoney/`, `OAntagonista/`) tem `<Módulo>SourceModuleTests`, com a definição (chave, idioma, host e feeds), e `<Módulo>DiscoveryTests`, que herda `RssSourceDiscoveryTests` (ou `PagedRssSourceDiscoveryTests`) e confere os itens listados. Além disso:

| Classe | O que protege |
| --- | --- |
| `BbcBrasilDiscoveryTests` | Só as páginas do serviço brasileiro (`/portuguese/`) entram; o encurtador `bbc.in`, os outros serviços de idioma e as páginas de vídeo (`/portuguese/watch/`) ficam de fora |
| `BbcBrasilArticleExtractorTests` | Parágrafos e intertítulos em ordem, sem byline, crédito e legenda de foto, blocos laterais nem a equipe de produção; URL canônica; falha em layout desconhecido |
| `AgenciaPublicaDiscoveryTests` | Episódios de podcast deixados de fora |
| `InfoMoneyArticleExtractorTests` | Parágrafos, intertítulos, listas e citações em ordem, sem anúncio, chamadas de newsletter e do planner, "Leia também" nem item de lista que é só link para outra matéria; URL canônica; falha em layout desconhecido |
| `OAntagonistaDiscoveryTests` | "Lado OA" (`/ladooa/`) e páginas de vídeo deixados de fora, nas duas páginas do feed |
| `OAntagonistaArticleExtractorTests` | Texto do genérico sem o "Leia mais" e sem a chamada final do site |

### `ArticleMonitor.IntegrationTests`

Usa a composição real da aplicação no SQL Server 2025. Um único container serve a suíte inteira (`SqlServerFixture`), e cada teste cria o seu banco.

Há uma pasta por composição testada, cada uma com o host que a sobe:

- **`Collection/`**: a composição do worker (`TestApplication`). Só a fonte, as páginas e o relógio são falsos (`Fakes.cs`), e os logs ficam gravados para os testes conferirem.
- **`Api/`**: o `Program.cs` real da API, em memória (`TestApi`).

| Classe | O que protege |
| --- | --- |
| `ArticleRepositoryTests` | Busca de artigos existentes por hash, inserções concorrentes do mesmo artigo, texto íntegro após a compressão Brotli e listagem dos últimos artigos gravados |
| `CollectionCycleTests` | Registro único dos módulos, nome do módulo copiado para a fonte, execuções presas viram `Interrupted`, ciclo de recuperação completo, fonte desativada, nenhuma coleta antes do próximo horário segundo ciclo sem novos artigos e log de fim do ciclo com as fontes coletadas |
| `KeywordApiTests` | A API real em memória (`WebApplicationFactory`): cadastro pendente com `Location`, `409` para a mesma palavra sem caixa e acento (inclusive em cadastros concorrentes), `400` com o campo inválido, paginação até a última página, remoção e novo cadastro, e `401` sem a chave certa |
| `SearchApiTests` | Busca em ordem do mais recente, com o limiar pedido ou o padrão da configuração; resultado com artigo, partes, termos e trecho; páginas sem repetir nem pular; só os artigos da palavra; `404`, `409` para palavra sem nuvem, `400` com o parâmetro e `401` sem a chave. Busca de palavras pelo começo, sem acento e caixa, com `%` e `_` como texto |
| `ChannelApiTests` | Ligação com o limiar padrão, `404` para palavra inexistente e `400` com o campo; resumo que espera o score chegar à ligação, com os 10 mais relevantes até ela e listado mesmo vazio; novos a partir do limiar, do mais antigo, até serem confirmados; `409` para entrega fora de hora, de outro canal ou repetida, e para posição que volta; pausa sem entregas até ligar de novo; ligar no mesmo canal mantém o enviado, em outro recomeça; desligar e remover a palavra param as entregas; canal na listagem das palavras; `401` sem a chave |
| `StatusApiTests` | Banco vazio; só a última execução de cada fonte, em ordem de chave, com lacuna e conteúdo degradado; fonte sem execução; palavras por estado; artigos depois do mais recente embutido; `401` sem a chave |
| `OpenApiTests` | Especificação OpenAPI e página do Scalar servidas sem a chave em `Development`, com as rotas e o header da chave, e ausentes nos demais ambientes |
| `ScoreRepositoryTests` | Scores gravados com as partes, o cursor e a explicação em JSON, leitura dos artigos não expirados por `Id` com o embedding do modelo da regra, só palavras `Ready`, cascade ao remover a palavra ou o artigo, reinício que apaga só os scores da palavra, lote descartado com a palavra removida e CHECK do piso |
| `RetentionRepositoryTests` | Expiração do não relevante depois da janela e do relevante depois da folga, sem texto e sem embedding, com título e scores mantidos; limite de `Id` julgado; lote que nunca expira o mesmo artigo duas vezes; remoção só dos expirados antes do corte, com os scores; `REORGANIZE` com o usuário da aplicação; CHECK que recusa um expirado com texto |
| `EmbeddingRepositoryTests` | Ida e volta do `vector(256)` da palavra e do artigo, palavras e artigos a embutir por modelo, expiração e último embutido, embedding de outro modelo substituído, lote descartado com um artigo removido, `RowVersion` da palavra e cascade ao remover o artigo |
| `OperationsQueriesTests` | Tamanho do banco lido dos metadados do SQL Server: arquivos de dados e de log, com o usado dentro do alocado |

O `KeywordApiTests` roda sobre o `TestServer`, que não aplica os limites do Kestrel. O `413` de corpo grande é conferido manualmente, com a API rodando ([README](../README.md#how-to-run)).

### `ArticleMonitor.LiveTests`

Testes de **contrato ao vivo**: os módulos de fonte contra os sites reais, pelo pipeline HTTP real (robots.txt, rate limit, HTTPS, só endereços públicos). Pegam o que as fixtures não pegam: o site mudou os feeds, o HTML ou o robots.txt.

| Classe | O que protege |
| --- | --- |
| `SourceLiveTests` | Base de todas as fontes. Cada feed responde e lista artigos nos hosts da fonte, com URL HTTPS, título e data; itens fora dos hosts são tolerados, porque o núcleo os descarta. Os 3 artigos mais recentes de cada host não redirecionam para fora da fonte, e o extrator do módulo os lê com pelo menos `MinExtractedChars` caracteres, sem depender do fallback do núcleo, lendo o feed sob demanda, como o núcleo, para um feed paginado não ser lido inteiro. O canonical pode apontar para outro site (matéria republicada), porque o núcleo então mantém a URL listada, mas precisa ser uma URL HTTPS. Uma página 404 é pulada, porque o feed às vezes lista matéria retirada do ar, e o teste só falha se todas as tentadas derem 404 |
| `G1LiveTests`, `BbcBrasilLiveTests`, `BrasilDeFatoLiveTests`, `AgenciaPublicaLiveTests`, `MeioBitLiveTests`, `ManualDoUsuarioLiveTests`, `InfoMoneyLiveTests`, `OAntagonistaLiveTests` | Uma subclasse por fonte, em `SourcesLiveTests.cs`, que declara os feeds e os hosts |
| `PagedFeedsLiveTests` | Cada feed paginado (InfoMoney e O Antagonista) ainda pagina: a segunda página acrescenta itens, e as duas juntas seguem do mais novo para o mais antigo |
| `EmbeddingLiveTests` | O Ollama local devolve vetores de 256 dimensões e norma 1 para um artigo sem lead e uma palavra sem descrição, e um artigo do tema fica mais próximo da palavra que um sem relação |

- **Só estrutura:** nunca conferem um artigo específico, porque as matérias mudam todo dia. O texto baixado não é gravado.
- **Educados:** poucas requisições por fonte (uns 20 s no G1), com o mesmo User-Agent e as mesmas regras do worker.
- **Explícitos:** compilam com a solução, então não ficam desatualizados, mas só rodam quando pedidos:

```bash
dotnet test --project tests/ArticleMonitor.LiveTests -- --explicit only
```

Rode ao alterar um extrator, um discoverer ou o pipeline HTTP, e quando o alerta de conteúdo degradado aparecer. Uma falha diz a URL e o motivo, por exemplo `extraction failed (G1 article body not found.)`. Assim dá para separar um site que mudou de uma rede fora do ar.

### Regressões protegidas

| Comportamento que não pode voltar | Teste |
| --- | --- |
| Links de "leia também" e chamadas promocionais no texto do artigo, que gerariam match falso com palavras-chave | `Leaves_out_boilerplate_related_links_and_page_chrome` |
| Contador de descobertos incluindo itens listados depois da parada | `Stops_at_known_articles_without_fetching_them` |
| Páginas ao vivo do G1 e de jogo do ge gravadas sem texto, porque não têm o corpo de matéria que o extrator procura | `Leaves_out_live_coverage_and_match_pages` |
| URL do feed da BBC com `at_*` nunca batendo com o canonical gravado, o que impediria a parada por conhecidos e baixaria as mesmas páginas a cada execução | `Normalizes_the_url` |
| Campos internos serializados no estado de descoberta | `Saves_only_the_http_validators_in_the_state` |
| Remoção de todos os `?` iniciais da query, que daria identidades diferentes à mesma URL ao normalizar de novo | `Normalizing_twice_gives_the_same_url` e `Normalizes_the_url` |
| Artigos conhecidos não consecutivos encerrando a descoberta antes da hora | `Known_articles_only_count_when_consecutive` |
| Execução seguinte parando nos artigos gravados por uma execução interrompida e perdendo os mais antigos que ela não alcançou | `Collects_what_an_unfinished_run_left_behind` |

### Monitoramento da extração

As fixtures não percebem quando um site muda de layout, porque continuam iguais. Quem percebe é a própria coleta: ao fim de cada execução, o worker registra um `Warning` quando a parcela de artigos novos que usaram o fallback ou ficaram só com o lead passa de `ContentAlertRate`, em execuções com pelo menos `ContentAlertMinArticles` artigos novos.

O fallback entra na conta porque, após uma mudança de layout, o extrator genérico costuma recuperar o texto, com pior qualidade, e o artigo não vira `LeadOnly`.

### Verificação manual contra o G1 real

Os testes ao vivo cobrem as fontes, mas não o worker inteiro com o banco e a agenda. Esse E2E e o smoke ficam fora de `dotnet test`, porque dependem de rede e de um conteúdo que muda sozinho. Vale repetir este roteiro ao alterar o pipeline de coleta ou um extrator:

1. Com o ambiente do [Setup](../README.md#setup) pronto e o banco vazio, rode o worker. **Smoke:** ele sobe e registra uma execução por fonte em `CollectionRuns`.
2. **Primeira coleta:** o gatilho é `CatchUp`, há artigos em `Added` e nenhuma falha. Compare o texto de três artigos com a página no navegador (`dotnet run --project src/ArticleMonitor.Worker -- articles 3`).
3. **Reinício:** pare e suba o worker de novo. Nenhuma coleta deve rodar antes do próximo horário.
4. **Máquina desligada:** com o worker parado, recue `LastCompletedRunStartedAt` da fonte para o dia anterior e suba o worker. Deve haver um único `CatchUp`, sem artigos duplicados e com `PossibleGap = false`.
