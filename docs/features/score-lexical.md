# Score lexical

O worker pontua cada artigo para cada palavra-chave `Ready` pelas palavras que o artigo usa: a própria palavra e os termos da nuvem, conforme onde aparecem (título, lead ou corpo) e quantas vezes. O score vai de 0 a 1 e é gravado com a explicação de onde cada termo apareceu. Vale para os artigos novos, para os já coletados quando uma palavra recebe a nuvem (match retroativo) e de novo quando a regra muda.

- **Requisitos atendidos:** [R5](../requirements.md#r5-relevância).
- **Decisões:** [ADR 0006](../adr/0006-matching-na-aplicacao.md) (matching na aplicação, com os analisadores do Lucene), [0008](../adr/0008-composicao-da-relevancia.md) (os critérios do score, substituído pelo [0012](../adr/0012-composicao-da-relevancia.md) só na composição) e [0010](../adr/0010-score-por-cursor-de-palavra.md) (cursor por palavra, assentamento e piso de gravação).
- **Modelo de domínio:** as invariantes de `LexicalScore`, `ArticleKeywordScore` e do cursor do `Keyword` estão no [domain.md](../domain.md).
- **Relevância:** o score lexical é a primeira parte da relevância. A composição com o embedding, a espera pelos embeddings no lote e a versão da regra estão em [Relevância](relevancia.md).
- **Fora do escopo:** a consulta pelo `/buscar` e a edição da nuvem. A edição precisa reiniciar o score da palavra (`Keyword.RestartScoring`).

## 1. Seleção do lote

`ScoringWorker` (Worker), `RelevanceScoring` (Application) e `ScoreRepository` (Infrastructure).

- O worker verifica a cada 30 segundos, num serviço separado da coleta e da nuvem, e nunca atrasa as duas.
- **Cursor:** cada palavra `Ready` guarda o `Id` do último artigo pontuado para ela (`ScoredThroughArticleId`). Um artigo novo fica acima de todos os cursores. Uma palavra que acabou de receber a nuvem começa em 0, e isso é o match retroativo. O mesmo mecanismo cobre os três casos.
- **Lote:** até 200 artigos acima do **menor** cursor, em ordem de `Id`, só os que a [retenção](retencao.md) ainda não expirou. Os expirados são pulados, então o retroativo alcança a janela e os relevantes ainda na folga ([ADR 0016](../adr/0016-processamento-pelos-artigos-nao-expirados.md)).
- **Assentamento:** o lote termina no primeiro artigo coletado há menos de 1 minuto. O `Id` é dado antes do commit, e com fontes gravando em paralelo um `Id` maior pode ficar visível antes de um menor. Um cursor que passasse do maior pularia o menor para sempre. Um minuto é muito mais do que a gravação de um artigo leva.
- Uma passada repete os lotes até nenhum cursor ficar abaixo do último artigo assentado. Cada lote tem o seu escopo de injeção de dependência, então a memória fica limitada a um lote.
- Palavras `Pending` e `Failed` não têm nuvem e não são pontuadas.
- O lote também espera pelos embeddings da palavra e dos artigos ([Relevância](relevancia.md#3-composição-no-score)).

## 2. Análise do texto

`LuceneTextAnalyzer` (Infrastructure), atrás de `ITextAnalyzer`, e `TextAnalyzerExtensions` (Application).

O artigo e os termos passam pela mesma cadeia, escolhida pelo idioma da fonte: tokenizador → minúsculas → stemmer → remoção de acentos.

| Entrada | Tokens | Por quê |
| --- | --- | --- |
| "Eleições", "eleição" | `eleica` | Flexão, caixa e acento não importam |
| "IA" em "A média subiu" | nenhum match | A comparação é por token, nunca por trecho de palavra |
| "Banco do Brasil" | `banc`, `do`, `brasil` | As stopwords ficam: sem elas, o termo perderia o "do" e não casaria mais |
| "Covid-19" | `covid`, `19` | O hífen separa, igual no artigo e no termo |

- **Ordem:** o stemmer roda antes da remoção de acentos, porque as regras dele usam os sufixos acentuados. Na ordem inversa, "eleições" vira `eleico` e não casa com "eleição".
- **Idioma:** fontes `pt*` usam o stemmer leve de português (`PortugueseLightStemFilter`). Os demais idiomas passam pela mesma cadeia sem stemmer, porque a nuvem é gerada em pt-BR.
- **Campos ausentes:** um artigo `LeadOnly` tem o corpo vazio, e um sem lead tem o lead vazio. Os dois pontuam pelo que têm.
- Cada artigo é analisado uma vez por lote, qualquer que seja o número de palavras. Os termos são analisados uma vez por palavra e idioma, por lote.

## 3. Cálculo

`LexicalScorer`, `ScoringText` e `ScoringTerm` (Domain).

```
sₜ    = pesoₜ × Posição(melhor ocorrência) × Frequência(total de ocorrências)
score = 1 − Π (1 − sₜ)
```

| Posição | Fator |
| --- | --- |
| Título | 1,0 |
| Lead | 0,7 |
| Corpo | 0,4 |

| Ocorrências | Fator |
| --- | --- |
| 1 | 0,8 |
| 2 | 0,9 |
| 3 ou mais | 1,0 |

- **Combinação (noisy-OR):** cada termo encontrado é uma evidência independente, e o score é a chance de pelo menos uma delas valer. O resultado fica entre 0 e 1. Termos distintos valem mais que um termo repetido, porque a frequência só satura dentro do próprio termo. Um termo fraco sozinho continua fraco: um genérico (peso ≤ 0,2) nunca passa de 20%.
- **A própria palavra:** entra como termo de peso 1. No título ou no lead, o score é no mínimo 0,80 (`KeywordInHeadlineFloor`). No corpo, não há piso.
- **Negativos:** um termo negativo no título ou no lead zera o score. No corpo ele é ignorado, porque costuma ser um "leia também" com outro assunto.
- **Termos de várias palavras:** casam só com os tokens na mesma ordem e em sequência, dentro do mesmo campo.
- O score é arredondado para 2 casas.

### Exemplos

Nuvem de "inflação": IPCA (sinônimo, 0,9), Selic e Copom (relacionados, 0,6), juros (0,5) e economia (genérico, 0,1).

| Artigo | Score |
| --- | --- |
| IPCA no título e 3× no corpo, juros no lead, Copom 2× no corpo | 94% |
| Futebol, com "economia" num "leia também" no rodapé | 3% (não gravado) |
| Só no corpo: juros 3× e Selic 1× | 35% |
| Só no corpo: juros 5× | 20% |
| Só no corpo: juros, Selic e Copom, 1× cada | 45% |
| "inflação" só no lead | 80% (piso) |

### Explicação

Cada score guarda os termos positivos encontrados, com quantas vezes apareceram no título, no lead e no corpo, da evidência mais forte para a mais fraca (`TermMatch`). Exemplo: `title: IPCA · lead: juros · body: IPCA (3×), Copom (2×)`.

## 4. Gravação

`ArticleKeywordScore` (Domain), `ScoreRepository` e `ArticleKeywordScoreConfiguration` (Infrastructure).

- **Piso:** só os scores a partir de 5% (`LexicalScore.MinStored`) são gravados. Abaixo disso é ruído, como um genérico num link de rodapé. Assim, a tabela cresce com os matches, e não com artigos × palavras. Nenhum artigo é descartado, mas uma consulta com limiar abaixo de 5% não acha esses pares.
- **Tabela `ArticleKeywordScores`:** chave `(KeywordId, ArticleId)`, que começa pela palavra porque toda leitura é de uma palavra. Remover a palavra ou o artigo remove a linha (`ON DELETE CASCADE`). Um CHECK garante o lexical (`Lexical`) entre 0,05 e 1; a relevância e a parte semântica estão em [Relevância](relevancia.md#4-gravação). A explicação fica numa coluna JSON (`Matches`), porque só é lida inteira, junto com o score.
- **Atomicidade:** os scores de um lote e os cursores das palavras são gravados na mesma transação. Se o processo cair no meio, o lote é refeito sem duplicar linhas.
- **Corrida:** uma palavra removida ou alterada durante o lote, ou um artigo removido, faz a gravação ser descartada (`RowVersion` ou chave estrangeira). A próxima passada refaz o lote com o estado novo.

## 5. Reprocessamento

`Keyword.RestartScoring` (Domain), `RelevanceScoring` (Application) e `ScoreRepository.TryRestartAsync` (Infrastructure).

- Cada palavra guarda a versão da regra com que foi pontuada (`ScoringVersion`). No início de cada passada, uma palavra com versão diferente da regra tem os scores apagados e o cursor zerado, numa só transação, e é pontuada de novo.
- A versão da regra é uma impressão digital que inclui `LexicalScorer.Version` ([Relevância](relevancia.md#5-reprocessamento)). Mudar qualquer fator, o piso ou a regra do lexical exige subir `LexicalScorer.Version`. Sem isso, os scores antigos ficam misturados com os novos.
- Ao receber a nuvem, a palavra começa com versão 0 e cursor 0, e a primeira passada lhe dá a versão atual.

## Medição

Toda passada com trabalho registra um log `Information`: artigos lidos, palavras, pares pontuados, scores gravados e o tempo (`Elapsed`). Um reprocessamento registra a versão antiga e a nova. As consultas estão em [observability.md](../observability.md#seq).

## Calibrar

O comando `score` do worker pontua os N artigos mais recentes para uma palavra `Ready`, com a nuvem gravada, e imprime cada um com a relevância, o score lexical e a explicação, sem gravar nada. Serve para ajustar os fatores com artigos reais ([README](../../README.md#worker)).
