# 0011. Embedding com o embeddinggemma em 256 dimensões, local pelo Ollama

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

A relevância combina o score lexical com a similaridade por embedding entre a palavra e o artigo ([ADR 0012](0012-composicao-da-relevancia.md)). O modelo precisa:
- entender português;
- rodar dentro do limite da máquina local (6 GB de VRAM e 3 GB de RAM) e, se o worker for para uma VPS sem GPU, também em CPU;
- caber na meta de 1 GB do banco ([R8](../requirements.md#r8-retenção)), com um vetor por artigo na janela de retenção.

Num spike com 766 artigos reais, quatro modelos locais foram comparados entre si e com o score lexical sozinho ([análise](analyses/modelos-embedding.md)). As opções de nuvem foram avaliadas pela documentação.

## Decisão

- O modelo é o **`embeddinggemma`** (308M parâmetros), servido pelo Ollama local, o mesmo servidor do LLM opcional ([ADR 0009](0009-provedores-do-llm.md)).
- Os vetores são cortados em **256 dimensões** (Matryoshka) e normalizados. Ocupam 1 KB por artigo, numa coluna `vector(256)` do SQL Server 2025.
- Os textos seguem os prompts do model card do modelo: `title: … | text: …` para o artigo e `task: search result | query: …` para a palavra.
- O artigo é embutido por título e lead. Sem lead, o título faz as duas vezes.
- Cada embedding guarda o rótulo do modelo (`ollama/embeddinggemma@256`). Um embedding de outro rótulo é tratado como inexistente.
- O acesso é por `IEmbeddingGenerator` do `Microsoft.Extensions.AI`, implementado pelo OllamaSharp, que já é dependência do projeto. Nenhum pacote novo.

## Alternativas consideradas

- **qwen3-embedding:0.6b:** com 256 dimensões, perde para o lexical sozinho no topo do ranking de Selic. Usa o dobro da VRAM e é 3 vezes mais lento em CPU.
- **bge-m3:** não foi treinado para cortar dimensões. Com 256 cai no Claude Code, e com 1.024 ocuparia 4 KB por artigo.
- **snowflake-arctic-embed2:** empata em qualidade, mas tem o dobro do tamanho e é 1,5 vez mais lento em CPU.
- **Modelos de nuvem** (Voyage `voyage-4-lite`, OpenAI `text-embedding-3-small`, Google `gemini-embedding-001`): o custo é irrelevante no volume esperado. Ficaram de fora porque:
  - o texto das matérias iria para terceiros, o que entra nos termos das fontes ([sources.md](../sources.md));
  - é mais uma conta e uma chave;
  - a aposentadoria do modelo pelo provedor obriga a refazer todos os embeddings.
- **Embedding na coleta:** acoplaria a coleta ao Ollama. Uma falha dele faria a coleta perder artigos ou ter um segundo caminho para completá-los.

## Consequências

- O Ollama, com o modelo baixado (`ollama pull embeddinggemma`), passa a ser requisito do worker. Sem ele, a coleta e a nuvem seguem, e o score espera ([ADR 0012](0012-composicao-da-relevancia.md)).
- Trocar de modelo, ou de número de dimensões, exige gerar de novo todos os embeddings e recalibrar os limites da similaridade, que dependem do modelo.
- O desempenho medido foi de 15 ms por artigo na GPU e 67 ms em CPU. Mil artigos por dia custam pouco mais de 1 minuto de CPU.
- O vetor de 256 dimensões ocupa cerca de 60 MB na janela de 60 dias, com 1.000 artigos por dia.
