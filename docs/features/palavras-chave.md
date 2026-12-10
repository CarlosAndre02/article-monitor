# Palavras-chave

O usuário cadastra os temas que quer acompanhar, consulta os que já cadastrou e remove os que não interessam mais, pela API. No Discord, isso é o `/palavra` ([bot-discord.md](bot-discord.md)). Cada palavra nasce pendente: a nuvem de termos dela é gerada depois, pelo worker ([nuvem-de-termos.md](nuvem-de-termos.md)).

- **Requisitos atendidos:** [R4 e R6](../requirements.md#requisitos).
- **Decisões:** [ADR 0002](../adr/0002-tres-processos-e-um-banco.md) (API separada, com chave compartilhada) e [0007](../adr/0007-nuvem-de-termos-no-worker.md) (a API grava a palavra pendente e não espera o LLM).
- **Modelo de domínio:** as invariantes de `Keyword`, `KeywordText` e `KeywordDescription` estão no [domain.md](../domain.md). Aqui ficam as regras de cada operação, na Application (`Keywords/`) e na API (`Keywords/`).

## 1. Cadastro

`POST /keywords` com `{ "text": "...", "description": "..." }`. `KeywordEndpoints` (API), `KeywordRegistry` (Application) e `KeywordText` (Domain).

### Normalização

O texto e a descrição vêm de uma pessoa e são normalizados antes de qualquer validação:

1. Caracteres invisíveis (controles, bidi, zero-width) são removidos. Eles fariam dois textos iguais na tela serem diferentes, ou embaralhariam a exibição.
2. Espaços, quebras de linha e tabs viram um espaço só, e as pontas são aparadas.
3. Acentos são compostos (Unicode NFC), então "ç" digitado como "c" + cedilha combinante vira o mesmo "ç".

Depois disso:

- **Palavra**: de 1 a 100 caracteres, com pelo menos uma letra ou dígito. Acima do limite, a palavra é recusada, nunca truncada.
- **Descrição**: opcional, até 500 caracteres. Vazia equivale a não ter descrição. Diz o que o usuário entende pelo tema e serve de contexto para a nuvem e para a relevância.

Entrada inválida responde `400`, com o campo e a regra em `errors`, e nada é gravado.

### Identidade da palavra

Duas palavras são a mesma quando são iguais sem acentos e sem diferença de caixa: "Inflação", "inflacao" e "INFLAÇÃO" são uma palavra só, assim como "IA" e "ia". O texto exibido continua o que foi digitado no cadastro.

- A chave de comparação (`ComparisonKey`) é calculada no Domain e tem índice único no banco, com collation binária, para o banco comparar exatamente como o Domain.
- Uma duplicata responde `409`. O repositório consulta a chave antes de inserir. Se duas requisições passarem juntas pela consulta, o índice único recusa a segunda, que também vira `409`.
- Por consequência, palavras que só diferem no acento, como "pais" e "país", não coexistem.

### Estado inicial

A palavra é gravada como `Pending`, devida para geração desde o cadastro, e a resposta é `201`, com `Location` apontando para ela. A API não chama o LLM: uma nuvem leva alguns segundos, mais do que os 3 que o Discord dá para responder, e uma falha do provedor só se resolve com novas tentativas espaçadas. Enquanto não está `Ready`, a palavra não pontua nenhum artigo. A geração, as tentativas e o estado `Failed` estão em [nuvem-de-termos.md](nuvem-de-termos.md).

## 2. Consulta

`KeywordEndpoints` (API) e `IKeywordQueries` (Application), implementado por `KeywordQueries` (Infrastructure).

- **Listagem** (`GET /keywords?limit=&after=`): ordem de cadastro, de 1 a 100 por página, 25 por padrão. A resposta traz `nextAfter`, que é passado como `after` para ler a próxima página, e vem nulo na última.
- Cada palavra traz o canal a que está ligada (`channel`), ou nulo ([Canais por palavra](canais.md#1-ligação)).
- A paginação é por chave (keyset, `Id > after`), e não por offset. Por isso, o custo de uma página não cresce com a profundidade, e uma palavra cadastrada ou removida durante a leitura não faz outra pular nem se repetir.
- **Busca por prefixo** (`search=`): lista só as palavras que começam com o texto, sem diferença de acento ou caixa ("infla" acha "Inflação"). É o que o autocomplete do bot usa.
  - O texto passa pela mesma limpeza e pela mesma chave de comparação da palavra (`KeywordText.FoldForSearch`), e a busca compara o começo da `ComparisonKey`. Por isso, a consulta usa o índice único da chave.
  - `%`, `_` e `[` valem como texto, e não como curinga do `LIKE`.
  - Vazio, ou só com espaços, não filtra. Acima de 100 caracteres, nenhuma palavra caberia, e a resposta é `400`.
- **Por id** (`GET /keywords/{id}`): traz também a nuvem de termos e o estado da geração ([Leitura](nuvem-de-termos.md#6-leitura)). `404` quando não existe.

## 3. Remoção

`DELETE /keywords/{id}`. `KeywordRegistry` (Application) e `KeywordRepository` (Infrastructure).

- Remove a palavra e **tudo o que foi gerado a partir dela**: nuvem de termos, relevância dos artigos, a ligação com um canal e o feedback 👍/👎. Toda tabela derivada da palavra referencia `Keywords` com `ON DELETE CASCADE`, então a remoção é uma única instrução, atômica, e não deixa registros órfãos.
- O feedback removido deixa de servir para recalibrar pesos e limiar ([R7](../requirements.md#r7-feedback)).
- Os artigos que eram relevantes só por aquela palavra voltam à regra comum de retenção ([R8](../requirements.md#r8-retenção)).
- Responde `204`, ou `404` quando a palavra não existe. Depois da remoção, a mesma palavra pode ser cadastrada de novo, e começa do zero.

## Pipeline da API

Vale para todas as rotas, em [Program.cs](../../src/ArticleMonitor.Api/Program.cs).

- **Autenticação**: toda requisição leva a chave no header `X-Api-Key`. Sem ela, ou com uma chave errada, a resposta é `401`. A autenticação é a política padrão (fallback), então uma rota nova já nasce protegida.
  - A chave vem de `Api:Key` (`Api__Key` no ambiente) e precisa ter pelo menos 32 caracteres. Sem ela, a API não sobe.
  - A comparação é feita entre hashes, em tempo constante, e não revela o tamanho da chave nem quantos caracteres conferem.
- **Tamanho da requisição**: o corpo é limitado a 16 KB no Kestrel. Acima disso, a resposta é `413`. O limite vem do código porque o Kestrel não lê `Limits` da configuração.
- **Erros**: todo erro responde em ProblemDetails (`application/problem+json`), inclusive `401`, `404` e `413`. Um erro inesperado responde `500` sem stack trace, e o detalhe fica só no log.
- **Contratos**: os DTOs ficam no projeto `ArticleMonitor.Contracts`, separado dos tipos do Domain e dividido com o bot ([ADR 0013](../adr/0013-bot-discord-net-e-contracts.md)). O status sai como texto (`"Pending"`), então um cliente depende só desses records.
- **Especificação OpenAPI**: gerada a partir dos endpoints, em `/openapi/v1.json`, e só em `Development`. Fora dele, seria um mapa da API aberto a quem a alcança. Em `Development`, é lida sem a chave, para que ferramentas consigam abri-la.
  - A página `/scalar` (Scalar) lê a especificação e permite chamar a API. Segue a mesma regra: só em `Development` e aberta sem a chave. As chamadas feitas por ela exigem a chave, digitada na própria página e nunca escrita no HTML. Os scripts da página vêm embutidos no pacote, então ela não carrega nada de fora.
  - Descreve rotas, campos, status e o header da chave. As regras de negócio continuam aqui.
  - Os status vêm dos `TypedResults` de cada endpoint. Os que nascem fora dele (`401` da autenticação, `409` do caso de uso, `413` do Kestrel) são declarados à mão em cada grupo de endpoints. Um status novo que não venha de `TypedResults` também precisa ser declarado.
