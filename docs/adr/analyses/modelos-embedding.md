# Avaliação: modelos de embedding para a relevância

Comparação dos modelos de embedding e da composição com o score lexical ([ADR 0011](../0011-embeddinggemma-local.md), [ADR 0012](../0012-composicao-da-relevancia.md)), feita em 2026-12-09 sobre os artigos coletados do G1.

## Conclusão

- **Modelo: `embeddinggemma` com 256 dimensões.** Empata ou supera os outros na qualidade, é o menor e é de 1,5 a 3 vezes mais rápido em CPU.
- **O ganho está na ordem do topo, não na separação.** O score lexical sozinho já separa os candidatos do tema dos demais (AUC de 0,98 a 1,00). Combinado com o embedding, os primeiros do ranking passam a ser do tema: no Selic, 8 dos 10 primeiros, contra 5 do lexical sozinho.
- **A combinação ajuda com qualquer um dos quatro modelos.** A diferença entre o embeddinggemma e o arctic-embed2 não é conclusiva.
- **Limites:** 2 palavras, 766 artigos e um só avaliador. Os valores de α, baixo e alto são o ponto de partida, a recalibrar com o feedback.

## Método

- **Dados:** os 766 artigos do banco, com o título e o lead gravados.
- **Gabarito:** os candidatos lexicais (score ≥ 5%) de Selic (207) e Claude Code (180) foram rotulados em três graus: sobre o tema, tangencial e sem relação. Dengue ficou fora da métrica, porque só 3 dos 17 candidatos têm alguma relação.
- **Métrica:**
  - **precisão no topo (R-precision):** dos N primeiros do ranking, quantos são relevantes, com N igual ao total de relevantes;
  - **AUC:** para conferir a separação entre relevantes e não relevantes.
- **Textos:** os prompts de cada model card. No embeddinggemma, `title: … | text: …` para o artigo e `task: search result | query: …` para a palavra. A palavra entrou com a descrição e os termos positivos de maior peso.
- **Composição testada:** `R = α·L + (1−α)·S`, com α de 0,3, 0,5 e 0,7. `S` é o cosseno reescalado: `baixo` é a mediana dos artigos que não são candidatos, e `alto` é o cosseno do N-ésimo candidato.
- **Máquina:** Radeon RX 6650 XT (8 GB, Vulkan) e Ryzen 5 5600X.
- **Recursos:**
  - VRAM lida do sysfs da placa;
  - RAM do processo `llama-server` do Ollama;
  - o modelo descarregado (`ollama stop`) antes de cada medição.

## Recursos

| Modelo | Download | Dimensões | GPU: VRAM / RAM / ms por artigo | Só CPU: RAM / ms por artigo |
| --- | --- | --- | --- | --- |
| embeddinggemma (308M, BF16) | 621 MB | 768, cortável para 512, 256 e 128 | 0,67 GB / 0,78 GB / 15 | 0,72 GB / 67 |
| qwen3-embedding:0.6b (596M, Q8) | 639 MB | 1024, cortável | 1,23 GB / 0,80 GB / 23 | 1,24 GB / 198 |
| bge-m3 (567M, F16) | 1,2 GB | 1024, não cortável | 0,72 GB / 0,27 GB / 27 | 1,34 GB / 101 |
| snowflake-arctic-embed2 (567M, F16) | 1,2 GB | 1024, cortável | 0,69 GB / 0,27 GB / 27 | 1,34 GB / 101 |

Todos cabem no limite de 6 GB de VRAM e 3 GB de RAM. Com 1.000 artigos por dia, até o mais lento em CPU leva cerca de 3 minutos por dia.

## Qualidade

Precisão no topo, com 256 dimensões e α = 0,5:

| | Só lexical | embeddinggemma | qwen3 0.6b | bge-m3 | arctic-embed2 |
| --- | --- | --- | --- | --- | --- |
| Selic, artigos sobre o tema | 0,50 | 0,80 | 0,50 | 0,80 | 0,80 |
| Claude Code, sobre o tema ou tangenciais | 0,58 | 0,79 | 0,83 | 0,62 | 0,83 |

- **Com 256 dimensões,** o qwen3 perde no Selic, e o bge-m3 cai no Claude Code porque não foi treinado para cortar.
- **α entre 0,3 e 0,7** deu resultados parecidos. 0,5 foi o melhor no topo.
- **A escala do cosseno muda com o modelo:** a mediana dos artigos sem relação vai de 0,03 no arctic-embed2 a 0,34 no bge-m3. No embeddinggemma, um artigo sem relação fica em torno de 0,12 e um do tema em torno de 0,40 a 0,43.

### Exemplos

Com o embeddinggemma, baixo 0,12, alto 0,40 e α 0,5:

| Palavra | Artigo | L | cos → S | R |
| --- | --- | --- | --- | --- |
| Selic | Ata do Copom: expectativas de inflação exigem juros mais altos | 0,96 | 0,60 → 1,00 | 0,98 |
| Selic | Galípolo diz que percepção de risco explica juros altos | 0,60 | 0,35 → 0,82 | 0,71 ↑ |
| Selic | Bets tiraram R$ 40,4 bi do orçamento das famílias | 0,52 | 0,15 → 0,12 | 0,32 ↓ |
| Claude Code | Apple restringe sugestões de termos no iPhone | 0,57 | 0,20 → 0,27 | 0,42 ↓ |
| Claude Code | Meta Muse e ChatGPT Dot: como funcionam as IAs que trabalham por você | 0,41 | 0,37 → 0,91 | 0,66 ↑ |
| Claude Code | Anthropic, dona do Claude, tem IPO estimado em US$ 1,4 tri | 0,83 | 0,47 → 1,00 | 0,92 |

O caso da Apple é o que um LLM nos casos limítrofes resolveria: o artigo cita o produto no corpo, mas trata do teclado do iPhone. O embedding já o derruba de 57% para 42%.

## Nuvem

Avaliados pela documentação, não medidos. O volume estimado é de cerca de 4,5M tokens por mês: 1.000 artigos por dia, com cerca de 150 tokens cada.

| Opção | Preço por 1M de tokens | Dimensões | Custo por mês |
| --- | --- | --- | --- |
| Voyage `voyage-4-lite` | US$ 0,02; os primeiros 200M tokens são grátis | 256 a 2048 | ~US$ 0,09 |
| OpenAI `text-embedding-3-small` | US$ 0,02 | até 1536, reduzível | ~US$ 0,09 |
| Google `gemini-embedding-001` | ~US$ 0,15 | 3072, reduzível para 1536 e 768 | ~US$ 0,70 |

O custo é irrelevante nas três. O que pesa contra está no [ADR 0011](../0011-embeddinggemma-local.md#alternativas-consideradas).

## Não testados

- **Modelos de nuvem:** a qualidade não foi medida, porque exigiria enviar título e lead das matérias a eles. O gabarito do spike serve para medi-los com o mesmo método.
- **Mais de 256 dimensões no embeddinggemma:** 256 já superou o lexical sozinho, e cada dobro de dimensões dobra o espaço.
- **O embedding em artigos sem match lexical:** fora da decisão de só ajustar os candidatos, sem gabarito para eles.
