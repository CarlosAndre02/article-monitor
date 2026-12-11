# Relevância

O worker gera um embedding, um vetor que representa o sentido do texto, para cada palavra-chave `Ready` e para cada artigo que a [retenção](retencao.md) ainda não expirou. Ao pontuar um par artigo × palavra que deu match lexical, combina o score lexical com a similaridade entre os dois embeddings numa relevância de 0 a 1. A relevância é gravada com as duas partes e com a explicação dos termos.

- **Requisitos atendidos:** [R5](../requirements.md#r5-relevância).
- **Decisões:** [ADR 0011](../adr/0011-embeddinggemma-local.md) (o modelo, local pelo Ollama), [0012](../adr/0012-composicao-da-relevancia.md) (a fórmula, a espera pelo embedding e a versão da regra) e [0010](../adr/0010-score-por-cursor-de-palavra.md) (cursor por palavra e reprocessamento).
- **Feature anterior:** o score lexical, o lote e o cursor estão em [Score lexical](score-lexical.md). Esta feature descreve o que muda neles.
- **Modelo de domínio:** as invariantes de `Embedding`, `RelevanceWeights`, `RelevanceScore`, `ArticleEmbedding` e do embedding do `Keyword` estão no [domain.md](../domain.md).

## 1. Embedding da palavra

`EmbeddingWorker` (Worker), `EmbeddingGeneration` (Application), `EmbeddingQuery` e `Keyword.CompleteEmbedding` (Domain).

- O worker verifica a cada 30 segundos, num serviço separado da coleta, da nuvem e do score.
- A passada começa pelas palavras: toda palavra `Ready` sem embedding do modelo configurado é embutida, uma por chamada.
- **Texto:** a palavra, a descrição e os 8 termos positivos de maior peso da nuvem (`EmbeddingQuery.For`).

  | Palavra | Texto |
  | --- | --- |
  | Selic, com descrição | `Selic: Taxa básica de juros do Banco Central. taxa Selic, juros reais, Copom` |
  | Selic, sem descrição | `Selic. taxa Selic, juros reais, Copom` |

  Os negativos ficam de fora: no texto do embedding, aproximariam a palavra do assunto que deveriam excluir.
- O embedding é gravado com o rótulo do modelo (`EmbeddingModel`, ex.: `ollama/embeddinggemma@256`).
- **Corrida:** se a palavra mudou ou foi removida enquanto era embutida, a gravação é descartada (`RowVersion`) e a palavra volta na próxima passada.
- Uma palavra recebe a nuvem uma só vez, então o embedding só é refeito quando o modelo muda.

## 2. Embedding do artigo

`EmbeddingGeneration` (Application) e `EmbeddingRepository` (Infrastructure).

- Depois das palavras, os artigos são embutidos em lotes de 32, em ordem de `Id`, só os não expirados ([ADR 0016](../adr/0016-processamento-pelos-artigos-nao-expirados.md)).
- **Seleção:** cada lote começa acima do maior `ArticleId` já embutido com o modelo. Os artigos são embutidos em ordem, então todo artigo abaixo dele já tem embedding ou expirou. A leitura são dois seeks, um no índice `(Model, ArticleId)` e outro na chave de `Articles`, e custa o mesmo com qualquer volume.
- **Assentamento:** o lote termina no primeiro artigo coletado há menos de 1 minuto (`ArticleSettling`), pelo mesmo motivo do [score](score-lexical.md#1-seleção-do-lote): o ponto de partida não pode passar por cima de um `Id` menor ainda sendo gravado.
- **Texto:** título e lead, no formato do modelo: `title: {título} | text: {lead}`. **Sem lead**, o título faz as duas vezes (`EmbeddingPrompt`). O corpo fica de fora, para que um artigo `LeadOnly` seja comparável aos demais.
- **Tabela `ArticleEmbeddings`:** uma linha por artigo, com o vetor numa coluna `vector(256)` e o rótulo do modelo. Remover o artigo remove a linha (`ON DELETE CASCADE`). Um embedding de outro modelo é substituído.
- **Corrida:** um artigo removido enquanto o lote era embutido viola a chave estrangeira, e o lote inteiro é descartado. A próxima passada o refaz, sem o artigo.

## 3. Composição no score

`RelevanceScoring` (Application) e `RelevanceScorer` (Domain).

O lote do score é o da [feature anterior](score-lexical.md#1-seleção-do-lote), com duas condições a mais:
- só as palavras com embedding do modelo da regra são pontuadas;
- o lote termina no primeiro artigo sem embedding do modelo da regra, além do primeiro não assentado.

Para cada par, o score lexical é calculado sempre. Só os pares com lexical a partir de 5% ganham a parte semântica:

```
cos = similaridade de cosseno entre o embedding do artigo e o da palavra
S   = clamp((cos − SimilarityLow) / (SimilarityHigh − SimilarityLow), 0, 1)
R   = LexicalWeight × L + (1 − LexicalWeight) × S
```

- **S** converte o cosseno para a escala do lexical. `SimilarityLow` é o cosseno típico de um artigo sem relação com a palavra (S = 0). `SimilarityHigh` é o de um artigo claramente do tema (S = 1). Entre os dois, cresce em linha reta.
- **R** é a média ponderada. Quando L e S discordam, R fica no meio: cai para um artigo que cita termos sem tratar do tema e sobe para um artigo do tema com poucos termos.
- **Piso de título:** com a própria palavra no título ou no lead, R é no mínimo 0,80 (`LexicalScorer.KeywordInHeadlineFloor`).
- Um termo negativo no título ou no lead zera o lexical, e o par não é gravado, qualquer que seja a similaridade.
- R e S são arredondados para 2 casas.

| Parâmetro (`Relevance`) | Valor | Faixa |
| --- | --- | --- |
| `LexicalWeight` | 0,5 | 0 a 1 |
| `SimilarityLow` | 0,12 | −1 a 1, menor que `SimilarityHigh` |
| `SimilarityHigh` | 0,50 | −1 a 1 |

### Exemplos

Selic, com os valores acima:

| Artigo | L | cos → S | R |
| --- | --- | --- | --- |
| BC deve manter juros em 13,75% ao ano nesta quarta | 0,96 | 0,50 → 0,99 | 0,98 |
| Mercado financeiro prevê juros de dois dígitos até 2030 | 0,83 | 0,37 → 0,66 | 0,74 |
| Bets tiraram R$ 40,4 bilhões do orçamento das famílias | 0,63 | 0,24 → 0,32 | 0,48 |
| "Selic" no título, sem relação semântica | 0,80 | 0,10 → 0 | 0,80 (piso) |

### Explicação

A explicação do score lexical ganha as duas partes. Exemplo: `relevância 71% · lexical 60% · semântica 82% · título: Selic · corpo: juros (3×)`.

## 4. Gravação

`ArticleKeywordScore` (Domain), `ScoreRepository` e `ArticleKeywordScoreConfiguration` (Infrastructure).

- `ArticleKeywordScores` guarda `Relevance`, `Lexical` e `Semantic` (`decimal(3,2)`), além da explicação.
- CHECKs: `Lexical` entre 0,05 e 1 (o piso de gravação continua no lexical), `Semantic` e `Relevance` entre 0 e 1.
- A atomicidade e a corrida são as da [feature anterior](score-lexical.md#4-gravação).

## 5. Reprocessamento

`ScoringRule` (Application), `Keyword.RestartScoring` (Domain) e `ScoreRepository.TryRestartAsync` (Infrastructure).

- **Versão da regra:** uma impressão digital (FNV-1a) de `LexicalScorer.Version`, dos três parâmetros de `Relevance` e do rótulo do modelo. O hash é estável entre processos e máquinas, ao contrário de `GetHashCode`.
- No início de cada passada, uma palavra com versão diferente tem os scores apagados e o cursor zerado, numa só transação. Depois é pontuada de novo, **só com inserções**, como uma palavra nova.
- Mudar qualquer parâmetro ou o modelo reprocessa todas as palavras sozinho. Uma mudança no código do lexical ainda exige subir `LexicalScorer.Version`.
- Uma palavra que acabou de receber a nuvem começa com versão 0 e cursor 0. A primeira passada lhe dá a versão atual sem apagar nada nem registrar reprocessamento.
- Trocar o modelo de embedding também invalida os embeddings: as palavras e os artigos são embutidos de novo com o modelo novo, e o score espera por eles.

## 6. Falhas e espera

`OllamaTextEmbedder` (Infrastructure), `EmbeddingGeneration` (Application) e `EmbeddingWorker` (Worker).

| Falha (`EmbeddingFailure`) | Causa |
| --- | --- |
| `Unavailable` | O Ollama não responde, ou recusa o modelo (não baixado) |
| `Timeout` | Nenhuma resposta dentro de `Embedding:Timeout` (1 minuto) |
| `InvalidResponse` | Quantidade de vetores diferente da pedida, menos de 256 dimensões, valor não finito ou vetor zero |

- Uma falha encerra a passada sem gravar nada do lote e registra um `Warning` com o motivo, o tamanho do lote e o tempo. Nada é pulado: a próxima passada recomeça do que falta.
- **Espera:** depois de uma passada com falha, o worker espera 30 s, depois 1, 2, 4 e 8 minutos, com teto de 10. Volta a 30 s na primeira passada sem falha, com um log de recuperação.
- **Alerta:** a partir da 5ª falha seguida, cerca de 8 minutos com o Ollama fora do ar, o log sobe para `Error`, porque o score dos artigos e palavras novos está parado. Na 5ª falha sai um [alerta](operacao.md#1-alertas), uma vez só, e outro na primeira passada que volta a funcionar.
- Uma exceção inesperada é registrada como `Error`, conta como falha e não derruba o worker.
- **O resto do worker não depende do embedding.** A coleta e a nuvem seguem. O score continua com o que já tem embedding e espera pelo restante.

## 7. Medição

Cada lote de artigos e cada palavra embutidos registram um log `Information` com a quantidade, o modelo e o tempo (`Elapsed`). A passada do score registra o mesmo da [feature anterior](score-lexical.md#medição). As consultas estão em [observability.md](../observability.md#seq).

## 8. Calibrar

O comando `score` do worker pontua os N artigos mais recentes para uma palavra `Ready`. Gera na hora o embedding da palavra e o dos artigos, sem gravar nada, e imprime cada artigo com a relevância, as duas partes e a explicação. Os três parâmetros podem ser trocados na linha de comando, para comparar com os mesmos artigos ([README](../../README.md#worker)).

- `SimilarityLow`: o cosseno dos artigos que claramente não são do tema.
- `SimilarityHigh`: a mediana do cosseno dos artigos que claramente são. Abaixo dela, S satura cedo e os artigos que só citam o assunto sobem para perto dos do tema.
- `LexicalWeight`: maior quando os termos da nuvem acertam mais que o sentido.
- O cosseno depende do modelo **e do texto da palavra**: uma nuvem mais rica aproxima a palavra dos artigos do tema e sobe os cossenos. Por isso a calibração usa nuvens geradas pelo modelo de produção.
- Para comparar valores, um gabarito com os candidatos lexicais de algumas palavras, rotulados como do tema, tangenciais ou sem relação, mostra quantos sem relação passam do limiar e quantos do tema ficam abaixo.

Cada valor novo na configuração reprocessa todas as palavras (seção 5).
