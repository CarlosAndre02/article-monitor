# Busca

A API lista os artigos de uma palavra-chave com relevância a partir de um limiar, dos mais recentes para os mais antigos. Cada resultado traz o link, o título, um trecho curto, a relevância com as duas partes e os termos que deram match, com onde apareceram. É a consulta por trás do `/buscar` ([bot-discord.md](bot-discord.md)).

- **Requisitos atendidos:** [R5 e R6](../requirements.md#requisitos).
- **Decisões:** [ADR 0002](../adr/0002-tres-processos-e-um-banco.md) (a API lê o que o worker gravou) e [0013](../adr/0013-bot-discord-net-e-contracts.md) (os contratos que a API e o bot dividem).
- **Feature anterior:** a relevância lida aqui é gravada pelo worker ([relevancia.md](relevancia.md)).

## 1. Requisição

`GET /keywords/{id}/articles?min=&limit=&after=`. `SearchEndpoints` (API).

| Parâmetro | Faixa | Sem ele |
| --- | --- | --- |
| `min` | 0 a 1 | `Search:DefaultMinRelevance` (0,60) |
| `limit` | 1 a 25 | 5 |
| `after` | o `nextAfter` da página anterior | primeira página |

Fora da faixa, a resposta é `400`, com o parâmetro em `errors`.

- O limiar é só um filtro da consulta. Nenhum artigo é descartado por relevância baixa na gravação ([Fora do escopo](../requirements.md#fora-do-escopo)), então um limiar mal escolhido não perde dados.
- O padrão vem da configuração da API, e não do bot: todo cliente que omite o `min` recebe o mesmo corte, e a resposta diz qual foi aplicado (`minRelevance`).

## 2. Palavra

`RelevantArticleSearch` (Application).

- `404` quando a palavra não existe.
- `409` quando ela não está `Ready`. Sem nuvem, nenhum artigo foi avaliado para ela, e uma lista vazia daria a entender que não há artigos.
- Uma palavra cuja regra mudou tem os scores apagados e refeitos pelo worker ([reprocessamento](relevancia.md#5-reprocessamento)). Enquanto isso, a busca lista só os artigos já pontuados de novo.

## 3. Ordem e paginação

`IRelevantArticleQueries` (Application), implementado por `RelevantArticleQueries` (Infrastructure).

- **Ordem:** do artigo coletado mais recentemente para o mais antigo. O `Id` do artigo cresce com a coleta, então a ordem é por `ArticleId` decrescente.
- **Paginação por chave**, como a das palavras ([Consulta](palavras-chave.md#2-consulta)): `nextAfter` é o menor `ArticleId` da página, e a próxima começa abaixo dele. Um artigo pontuado durante a leitura não faz outro pular nem se repetir. Vem nulo na última página.
- **Custo:** a leitura percorre a chave primária `(KeywordId, ArticleId)` de trás para frente, e o limiar filtra as linhas no caminho. Só os pares com score lexical a partir de 5% são gravados, então a leitura cresce com os matches da palavra, e não com o total de artigos. Nenhum índice extra é necessário.
- O texto do artigo não é lido: é grande, fica comprimido e não aparece no resultado.

## 4. Resultado

`ArticleExcerpt` (Application) e `RelevantArticleContracts` (Contracts).

- **Trecho:** o começo do lead, com no máximo 200 caracteres. Um lead maior é cortado no último espaço antes do limite, sem pontuação solta no fim, e termina em "…". Sem espaço, o corte cai no limite, sem partir um caractere em dois. Sem lead, não há trecho. O texto das matérias tem direitos autorais, então o resultado nunca traz o corpo ([Fora do escopo](../requirements.md#fora-do-escopo)).
- **Relevância:** `relevance`, `lexical` e `semantic`, de 0 a 1, como gravadas.
- **Termos:** `matches`, com quantas vezes cada termo apareceu no título, no lead e no corpo, do mais forte para o mais fraco. Quem exibe monta a explicação.
- **Fonte e datas:** a chave da fonte (`g1`), a publicação (quando a fonte informa) e a coleta.
- A resposta traz também o texto da palavra (`keyword`), para o cliente não precisar de outra chamada.
- Título e trecho vêm das fontes sem tratamento. Quem exibe precisa tratá-los como texto não confiável ([Segurança](bot-discord.md#segurança)).

## Pipeline da API

A autenticação, os limites e o formato dos erros são os da API ([Pipeline da API](palavras-chave.md#pipeline-da-api)).
