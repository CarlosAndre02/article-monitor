# 0012. Relevância como média ponderada do score lexical e da similaridade reescalada

- **Status:** Aceito
- **Data:** 2026-12-09
- **Substitui:** [0008](0008-composicao-da-relevancia.md)

## Contexto

O [ADR 0008](0008-composicao-da-relevancia.md) definiu os critérios do score lexical e propôs compor a relevância com a similaridade por embedding, deixando a forma da combinação em aberto.

O score lexical já separa bem os candidatos do tema dos demais, mas erra a ordem do topo, que é o que o `/buscar` mostra:
- um artigo que cita termos da nuvem sem tratar do tema fica acima de artigos do tema;
- um artigo do tema que usa poucos termos fica abaixo.

O spike de [modelos de embedding](analyses/modelos-embedding.md) mediu a combinação nos candidatos lexicais de duas palavras.

O cosseno entre embeddings não é uma porcentagem. No `embeddinggemma`, um artigo sem relação com a palavra fica em torno de 0,12, e um claramente do tema, em torno de 0,40. Os valores mudam com o modelo.

## Decisão

- **Similaridade reescalada:**
  ```
  S = clamp((cos − baixo) / (alto − baixo), 0, 1)
  ```
  `baixo` é o cosseno típico de um artigo sem relação (S = 0), e `alto` o de um artigo claramente do tema (S = 1).
- **Relevância:**
  ```
  R = α × L + (1 − α) × S
  ```
  `L` é o score lexical e `α` é quanto se confia nele.
- **Piso de título:** com a própria palavra no título ou no lead, R ≥ 0,80, a mesma regra do lexical. Sem o piso, a média o diluiria.
- **Valores iniciais:** α = 0,5, baixo = 0,12 e alto = 0,40, na seção `Relevance` da configuração.
- **Só os candidatos lexicais:** o embedding ajusta os pares com L ≥ 5%, os mesmos que o [ADR 0010](0010-score-por-cursor-de-palavra.md) grava. Um artigo sem nenhum termo da nuvem não entra só pela similaridade.
- **O score espera o embedding:** o lote de score para no primeiro artigo sem embedding, e uma palavra sem embedding não é pontuada. Nunca se grava só o lexical para completar depois.
- **Embedding num serviço próprio do worker** (`EmbeddingWorker`), separado da coleta e do score, com os vetores numa tabela à parte (`ArticleEmbeddings`).
- **Texto da palavra:** a palavra, a descrição e os 8 termos positivos de maior peso da nuvem.
- **Versão da regra:** uma impressão digital (FNV-1a) da versão do lexical, de α, baixo, alto e do rótulo do modelo. Mudar qualquer um reinicia o score de todas as palavras pelo mecanismo do ADR 0010: apaga os scores, zera o cursor e insere de novo.
- **A explicação** guarda o lexical e a parte semântica além da relevância.
- **O LLM nos casos limítrofes** (passo 3 do ADR 0008) fica fora.

## Alternativas consideradas

- **Cosseno bruto na média:** valores de 0,1 a 0,5 puxariam toda relevância para baixo, e a escala mudaria com o modelo.
- **Produto `L × S` ou máximo dos dois:** o produto zera um artigo do tema com poucos termos; o máximo mantém o falso positivo do lexical.
- **Embedding em todos os artigos, não só nos candidatos:** traria artigos sem nenhum termo da nuvem, que o spike não avaliou, e multiplicaria as linhas gravadas.
- **Gravar o lexical e completar depois com o embedding:** dois estados por par, e o `/buscar` mostraria uma relevância que muda sozinha.
- **Atualizar os scores no lugar (upsert) ao reprocessar:** deixaria pares antigos que caíram abaixo de 5% com a regra nova. Apagar e inserir de novo dá o mesmo resultado de uma palavra nova.
- **LLM nos casos limítrofes:** uma chamada por par, resposta variável entre execuções e reprocessamento caro. O embedding já derruba os falsos positivos do spike. O feedback 👍/👎 ([R7](../requirements.md#r7-feedback)) dirá se os erros se concentram na zona cinzenta.

## Consequências

- Um artigo novo é pontuado depois do embedding, além do assentamento: de 1 a 2 minutos com o Ollama no ar. Com o Ollama fora, o score para até ele voltar, sem perder nada.
- α, baixo e alto vêm de 2 palavras e 766 artigos, avaliados por uma só pessoa. O feedback deve recalibrá-los. Cada ajuste reprocessa todas as palavras.
- Os limites da similaridade valem para um modelo. Trocar de modelo ([ADR 0011](0011-embeddinggemma-local.md)) exige recalibrá-los.
- O comando `score` do worker mostra L, S e R de cada artigo e aceita os três valores como parâmetro, para calibrar sem gravar.
