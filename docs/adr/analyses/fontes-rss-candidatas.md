# Avaliação: fontes candidatas via RSS

Verificação de 16 sites de notícias brasileiros como novas fontes, feita em 2026-12-12. A pergunta era se cada um encaixa no modelo de fonte do projeto ([sources.md](../../sources.md), [ADR 0004](../0004-fontes-como-modulos-em-um-projeto.md)) lendo o RSS.

## Conclusão

- **Encaixam só com um módulo novo (5):** BBC News Brasil, Brasil de Fato, Agência Pública, Meio Bit e Manual do Usuário.
- **Encaixam com uma peça nova em `Common/` (3):**
  - O Antagonista e InfoMoney precisam de um discoverer RSS paginado.
  - A Folha de S.Paulo precisa de um parser de RSS 0.91 e da reescrita de links.
- **Não encaixam (8):**
  - paywall: Valor Econômico, Crusoé e Gazeta do Povo;
  - robots.txt: Canaltech e CNN Brasil;
  - verificação anti-bot nas páginas: Tecnoblog e The Intercept Brasil;
  - feed fora do padrão, com janela curta: Exame.
- **A peça nova que mais rende é o discoverer RSS paginado.** Ela atende duas fontes de alto volume e qualquer feed WordPress que aceite `?paged=N`.

## Critérios

Uma fonte encaixa no modelo quando:
- o feed é RSS 2.0 ou Atom válido e o `RssDiscoverer` o lê sem mudança;
- a janela do feed, o tempo entre o item mais novo e o mais antigo, é bem maior que o intervalo da agenda de coleta (4 h), para que nenhum artigo saia do feed antes de ser lido;
- o robots.txt libera o feed e as páginas para o token `article-monitor`, inclusive em cada host para onde houver redirecionamento;
- as páginas das matérias respondem sem desafio anti-bot;
- a página traz o texto completo, sem paywall. Fontes com paywall entram pela API oficial ([requirements.md](../../requirements.md#r2-fontes));
- o que é específico da fonte (filtro de itens, extrator) fica dentro do módulo.

## Método

- **Feeds:** cada feed passou pelo pipeline HTTP real do worker, montado como no `LiveSources` dos testes ao vivo. O pipeline faz a checagem de robots.txt em cada salto, rate limit, só HTTPS e só endereços públicos. Depois o feed foi lido pelo `RssDiscoverer`. User-Agent `article-monitor/0.1`.
- **Páginas:** as 2 matérias mais recentes de cada feed foram baixadas pelo `IPageFetcher` e lidas pelo `ReadabilityExtractor`, o extrator genérico. A Folha e a Exame foram baixadas fora do pipeline, porque o feed delas não passou do parser.
- **Bloqueios:** o tipo de cada resposta 403 foi conferido pelos cabeçalhos (`cf-mitigated: challenge` indica o desafio da Cloudflare). Nenhum bloqueio foi contornado.
- **Volume:** artigos por dia estimados pela janela de cada feed.
- **Termos de uso:** não foram lidos. Em [sources.md](../../sources.md), lê-los é sugestão, não requisito.

## Resultados

| Fonte | Feed | Volume e janela | Resultado | Motivo |
| --- | --- | --- | --- | --- |
| BBC News Brasil | `https://feeds.bbci.co.uk/portuguese/rss.xml` | Cerca de 5 por dia; 30 itens, uns 15 dias | Encaixa | Feed, robots.txt e páginas ok. O genérico abre com o crédito da foto ("Crédito, Reuters"), então vale um extrator próprio. Itens com o encurtador `bbc.in` ficam fora dos hosts e são descartados |
| Gazeta do Povo | `https://www.gazetadopovo.com.br/feed/rss/ultimas-noticias.xml` | Cerca de 140 por dia; 285 itens, 48 h | Não encaixa | Paywall. O HTML das amostras trouxe o texto completo, como no paywall poroso da Folha (Observações), e o site é de assinatura. `/feed/rss/` responde 403 |
| Brasil de Fato | `https://www.brasildefato.com.br/feed/` | Cerca de 54 por dia; 99 itens, 44 h | Encaixa | Texto limpo com o genérico |
| Agência Pública | `https://apublica.org/feed/` | Cerca de 5 por dia; 10 itens, 50 h | Encaixa | O feed mistura podcasts (`/podcast/`), que o genérico lê mal. O módulo os deixa de fora com o filtro do `RssDiscoverer` |
| Meio Bit | `https://meiobit.com/feed/` | Cerca de 1 por dia; 10 itens, 12 dias | Encaixa | Texto limpo com o genérico |
| Manual do Usuário | `https://manualdousuario.net/feed/` | Cerca de 2 por dia; 15 itens, 8 dias | Encaixa | Texto limpo. Os "post livre" são tópicos abertos da comunidade, curtos; candidatos a filtro |
| O Antagonista | `https://oantagonista.com.br/feed/` | Cerca de 240 por dia; 15 itens, 1,5 h | Peça nova | A janela é menor que o intervalo da agenda. O feed aceita `?paged=N`, então um discoverer paginado resolve. O genérico traz o rodapé "Nunca foi tão fácil ficar bem informado…" |
| InfoMoney | `https://www.infomoney.com.br/feed/` | Cerca de 70 a 100 por dia; 10 itens, cerca de 1 h no pico | Peça nova | Mesmo caso: janela curta, com `?paged=N`. Os feeds por seção vêm vazios. O genérico traz "Publicidade", chamadas de newsletter e "Planner InfoMoney", então vale um extrator próprio |
| Folha de S.Paulo | `https://feeds.folha.uol.com.br/emcimadahora/rss091.xml` | Cerca de 140 por dia; 100 itens, 17 h | Peças novas | O feed é RSS 0.91, que o `Rss20Serializer` recusa. Os links apontam para `redir.folha.com.br`, cujo robots.txt bloqueia tudo; o link real vem no próprio item, depois do `*`, e precisa ser reescrito. O texto vem completo no HTML, e o bloqueio do paywall é feito pelo navegador |
| Exame | `https://exame.com/feed/` | 25 itens, cerca de 4 h | Não encaixa | O XML é fora do padrão (`<enclosure>` com elemento filho, `pubDate` sem fuso), e o parser falha. A janela é igual ao intervalo da agenda e o feed não pagina. As páginas leem bem |
| Valor Econômico | `https://valor.globo.com/rss/valor/` | Cerca de 110 por dia; 100 itens, 22 h | Não encaixa | Paywall: o genérico trouxe 687 caracteres, quase todos de menu e chamadas |
| Crusoé | `https://crusoe.com.br/feed/` | Cerca de 2 por dia | Não encaixa | Paywall nas reportagens: a página traz "Atenção!" e a oferta de assinatura. Só as colunas vêm completas |
| Canaltech | `https://canaltech.com.br/rss/` | — | Não encaixa | O robots.txt proíbe `/rss/`. O único feed liberado, `/rss/google-assistente/`, tem 1 item de podcast |
| CNN Brasil | `https://www.cnnbrasil.com.br/feed/` | Cerca de 225 por dia | Não encaixa | O feed redireciona para `admin.cnnbrasil.com.br`, cujo robots.txt proíbe tudo. Os feeds por seção dão 404. O mesmo host libera `sitemap-news.xml` (2 dias, com título e data), mas isso pediria um discoverer de sitemap |
| Tecnoblog | `https://tecnoblog.net/noticias/feed/` | Cerca de 12 por dia; 50 itens, 4 dias | Não encaixa | As páginas respondem 403 com desafio da Cloudflare. O feed traz o texto completo em `content:encoded`, mas usá-lo muda o núcleo, que sempre baixa a página. O `/noticias/feed/` deixa de fora os "achados" (ofertas com link de afiliado) |
| The Intercept Brasil | `https://www.intercept.com.br/feed/` | Cerca de 1 por dia; 40 itens, 7 semanas | Não encaixa | Mesmo caso do Tecnoblog: desafio da Cloudflare nas páginas e texto completo no `content:encoded` |

## Observações

- **Volume:** Gazeta do Povo, Folha e O Antagonista somam mais de 500 artigos por dia, várias vezes o que a coleta recebe hoje. O custo cai no embedding, no score e no espaço ocupado até a retenção.
- **Sinais contra uso por IA:** os robots.txt de Folha, Gazeta do Povo, Tecnoblog e Canaltech vetam crawlers de IA pelo nome (GPTBot, ClaudeBot e outros). O token `article-monitor` não está nessas listas, mas o veto mostra como esses sites veem o uso automatizado do conteúdo.
- **Paywall poroso:** na Folha, o texto vem completo no HTML e o paywall é aplicado no navegador. O coletor, que não executa JavaScript, leria o texto sem passar pela medição. Os critérios técnicos não decidem esse caso.
- **Feeds por seção:** CNN Brasil e InfoMoney publicam a URL de feed por seção, mas ela vem vazia ou dá 404. Só o feed geral funciona.
