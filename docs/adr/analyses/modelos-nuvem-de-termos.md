# Avaliação: modelos para a nuvem de termos

Comparação dos modelos que geram a nuvem de termos ([ADR 0009](../0009-provedores-do-llm.md), [feature](../../features/nuvem-de-termos.md)), feita em 2026-12-07 para escolher o modelo padrão.

## Conclusão

- **Modelo padrão: Claude Haiku 5.5** (`claude-haiku-5-5`). É o único que conhece o noticiário brasileiro: traz Copom, Galípolo, IBS/CBS, Emenda Constitucional 132, PETR4, pré-sal, sorotipo DENV. Também é o único que gera negativos corretos; com o prompt final, só para a palavra ambígua (Manga → "mangueira", "Manga Larga") e nenhum para as outras.
- **Nenhum modelo local serve como padrão nem como alternativa.** Todos inventam nomes e erram os negativos em todas as rodadas. Um negativo exclui a notícia ([ADR 0008](../0008-composicao-da-relevancia.md)), então esse erro descarta notícias certas, e é pior que um termo positivo errado.
- O suporte ao Ollama continua no código, para testar modelos locais no futuro sem mudar a implementação. Nenhum modelo local fica instalado.
- A falha dos modelos locais é de conhecimento, não de configuração. A temperatura baixa e o prompt com exemplo tiraram os erros de sorteio e de formato, mas os termos inventados e os negativos errados continuaram. Para um modelo local substituir o Haiku, ele teria que conhecer o noticiário brasileiro. Essa é a primeira coisa a verificar num candidato novo, com o mesmo teste.

## Método

- **Palavras** (palavra | descrição): Inflação | Preços ao consumidor no Brasil; IA | Inteligência artificial; Selic | Taxa básica de juros do Banco Central; Reforma tributária; Manga | Quadrinhos japoneses; Petrobras; Dengue | Epidemias e saúde pública. O conjunto mistura siglas, palavras ambíguas e palavras sem descrição.
- **Geração:** cada nuvem saiu do comando `cloud` do worker, com o mesmo prompt e schema de produção.
- **Avaliação:** os termos de cada modelo foram lidos lado a lado, sem métrica automática.
- **Máquina:** Ollama com a Radeon RX 6650 XT (8 GB) pelo Vulkan.
- **Recursos medidos:**
  - pico de VRAM, lido do sysfs da placa, descontando a VRAM já em uso antes de carregar o modelo;
  - pico de RAM do processo do modelo;
  - tempo total das 7 nuvens, com o modelo descarregado antes da primeira.
- **Limite dos modelos locais:** até 6 GB de VRAM e 3 GB de RAM.
- **Rodadas:**
  1. qwen3.5:4b, gemma3:4b e phi4-mini, com o prompt inicial e a temperatura padrão de cada modelo.
  2. gemma3:4b, gemma4:e2b, qwen3:8b e Haiku, com as mesmas condições.
  3. Os mesmos quatro, com temperatura 0,2 nos locais e um prompt que diz que o negativo exclui a notícia e traz um exemplo. O gemma3:4b rodou 3 vezes, para medir a variação entre rodadas.

## Recursos

| Modelo | VRAM (pico) | RAM (pico) | 7 nuvens | Por nuvem |
| --- | --- | --- | --- | --- |
| phi4-mini | 2,9 GB | 0,5 GB | 35 s | 0,4–10 s |
| gemma4:e2b | 2,8 GB | 0,4–0,7 GB | 33–38 s | ~2 s (15 s na 1ª, que carrega o modelo) |
| qwen3.5:4b | 3,7 GB | 1,0 GB | 85 s | 6–23 s |
| gemma3:4b | 3,6–3,8 GB | 0,9–1,4 GB | 59–78 s | 4–16 s |
| qwen3:8b | 5,3 GB | 1,0–1,2 GB | 105–108 s | 12–22 s |
| claude-haiku-5-5 | — | — | 29–35 s | 3–5,5 s |

Todos os modelos locais rodaram 100% na GPU.

## Qualidade

**claude-haiku-5-5:** termos específicos e corretos, com pesos coerentes.
- Erros só na rodada 2: negativos estranhos em Dengue ("Dengue Dengue") e em Petrobras ("Petrobrás Distribuidora").
- Com o prompt da rodada 3, os dois erros sumiram.

**gemma3:4b:** o vocabulário mais rico entre os locais.
- **Inventa nomes e associações em todas as rodadas,** inclusive com temperatura 0,2:
  - Petrobras: "Renato Russo", "Petrobras Neio Braga", "Óleo de Lula", "Gestão Romário", "Controle Firmato";
  - Inflação: "Cônjuge";
  - Reforma tributária: "Imposto de renda" como sinônimo com peso 0,8, "PEC 40" e "PEC 241".
- **Os negativos excluem o próprio tema:**
  - Petrobras: "petróleo, combustível, gasolina, diesel";
  - Selic: "taxa de câmbio, dólar";
  - Inflação: "inflação de serviços".
- **Com temperatura 0,2:**
  - o começo de cada nuvem ficou estável entre as rodadas;
  - o modelo passou a repetir termos ("inflação e inflação" 6 vezes);
  - copiou o termo do exemplo ("mercúrio") como negativo de outras palavras.

**gemma4:e2b:** o mais rápido e o que menos inventa.
- **Poucos termos:** de 8 a 18.
- **Sinônimos amplos demais:** "reforma" e "tributária" soltos, "epidemia" como sinônimo de Dengue.
- **Negativos que excluem o tema:** em Dengue, "doença, mosquito, inseto"; em IA, "Cérebro, Pensamento".

**qwen3:8b:** quase não inventa palavras, mas erra o sentido.
- **Termos genéricos com peso alto:** "Preço" e "Custo" como sinônimos de Inflação; "juros" como sinônimo de Selic.
- **Negativos tratados como "outro assunto":** "voo, avião" em Dengue, "futebol, televisão" em Selic.
- **Negativos com a própria palavra:** em Dengue vieram 5 vezes "dengue".

**qwen3.5:4b:** inventa siglas ("IPCABD").

**phi4-mini:** o mais fraco. Gerou nuvens curtas, inventou termos ("Inteligência Artificiosa", "IA Malu") e devolveu uma resposta inválida em Petrobras.

## Ajustes que ficaram

- **Temperatura 0,2 nos modelos locais.** Os modelos do Ollama vêm com temperatura de conversa (1,0 no Gemma). Com ela, um modelo pequeno sorteia palavras improváveis. O Haiku fica com a temperatura padrão, porque recusa qualquer outro valor.
- **O prompt diz que um negativo exclui a notícia e dá um exemplo** com uma palavra que não é de nenhum tema do teste.
- **O prompt proíbe termos que juntam a palavra a outra,** como "dengue-sintomas".

## Não testados

- **Não couberam no limite de memória:** qwen3.5:9b (5,6 GB + 0,9 GB do projetor de imagem), gemma4:e4b (5,5 GB + 1,0 GB) e ministral-3:8b (6,0 GB).
- **Licença:** aya-expanse:8b é forte em português, mas sua licença não permite uso comercial.
- **Mesma faixa de 8B dos testados:** llama3.1:8b, granite4.2:8b e ministral-3:3b. O qwen3:8b mostrou que a falta de conhecimento persiste nessa faixa.
