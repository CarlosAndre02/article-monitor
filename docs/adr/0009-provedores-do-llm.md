# 0009. Claude Haiku 5.5 como LLM padrão, com Ollama local como opção, atrás de `IChatClient`

- **Status:** Aceito
- **Data:** 2026-12-07

## Contexto

O worker gera a nuvem de termos de cada palavra-chave com um LLM ([ADR 0007](0007-nuvem-de-termos-no-worker.md)). A tarefa é curta, com ~500 tokens de entrada e ~600 de saída, e a resposta vem em JSON com schema, em pt-BR. Ela roda uma vez por palavra cadastrada, mais as novas tentativas.

A qualidade da nuvem pesa no score:
- um termo inventado soma pontos a notícias de outro assunto;
- um negativo errado exclui notícias do tema ([ADR 0008](0008-composicao-da-relevancia.md)).

O projeto roda local na maior parte do tempo, numa máquina com 16 GB de RAM e uma GPU de 8 GB (Radeon RX 6650 XT). Um modelo local pode ocupar no máximo 6 GB de VRAM e 3 GB de RAM. Na nuvem, o custo da tarefa é de centavos por mês ([análise](analyses/stack-dotnet.md#llm-e-embeddings-locais)).

## Decisão

- O gerador fala com o LLM por `IChatClient` (`Microsoft.Extensions.AI`). O provedor e o modelo vêm da seção `Llm` da configuração.
- **Padrão: Claude Haiku 5.5** (`claude-haiku-5-5`), pelo SDK oficial da Anthropic, com esforço (`effort`) `low` e a temperatura padrão, porque o modelo recusa qualquer outro valor.
  - A chave vem de `ANTHROPIC_API_KEY`, lida pela configuração: no user-secrets em desenvolvimento e em variável de ambiente fora dele.
  - Com o provedor Anthropic e sem a chave, o worker não inicia.
- **Opção local: Ollama, pelo OllamaSharp**, sem modelo definido. O raciocínio (thinking) fica desligado, porque a nuvem não precisa dele e um modelo pequeno gasta minutos com ele. A temperatura fica em 0,2, porque a padrão dos modelos locais (1,0 no Gemma) faz um modelo pequeno inventar termos.
- A resposta é pedida com JSON schema nos dois provedores e validada pelo Domain mesmo assim.

A escolha veio de uma [comparação de modelos](analyses/modelos-nuvem-de-termos.md):

| Modelo | Resultado |
| --- | --- |
| `claude-haiku-5-5` | Termos específicos do noticiário brasileiro; negativos só para a palavra ambígua |
| `gemma3:4b` | Melhor local: vocabulário rico, mas inventa nomes e gera negativos que excluem o tema, em todas as rodadas |
| `gemma4:e2b` | Rápido, poucos termos, sinônimos amplos demais e negativos que excluem o tema |
| `qwen3:8b` | Quase não inventa, mas tem termos genéricos com peso alto e negativos que são "outro assunto" |
| `qwen3.5:4b` | Inventa siglas |
| `phi4-mini` | O mais fraco: nuvens curtas, termos inventados, uma resposta inválida |

## Alternativas consideradas

- **Um modelo local como padrão:** sem conta, sem chave e sem depender da internet. Mas nenhum modelo que cabe no limite de memória conhece o noticiário brasileiro, e todos erram os negativos. A temperatura baixa e um exemplo no prompt não resolveram, porque a falha é de conhecimento. Os modelos que caberiam só com mais memória (`qwen3.5:9b`, `gemma4:e4b`) ficam fora do limite da máquina.
- **Só `Microsoft.Extensions.AI.OpenAI`, pelos endpoints compatíveis com a API da OpenAI** (o `/v1` do Ollama e a camada de compatibilidade da Anthropic): um pacote só. Mas a camada da Anthropic serve para testar e comparar modelos, não para produção, e perde recursos como a saída estruturada garantida. E traria o SDK da OpenAI para falar com outros provedores.
- **Clientes HTTP próprios, só com `Microsoft.Extensions.AI.Abstractions`:** nenhuma dependência de terceiros, mas dois protocolos para manter e testar, cada um com seus erros e novas tentativas.

## Consequências

- **O padrão depende da internet e de uma conta na Anthropic.**
  - Se a API ficar fora do ar, as tentativas com espera ([feature](../features/nuvem-de-termos.md#tentativas-e-espera)) seguram a geração.
  - Se a chave faltar, o worker não sobe, em vez de gastar as tentativas de cada palavra.
- **Trocar de provedor ou de modelo é configuração.** Para testar outro modelo, local ou não, há o comando `cloud` do worker, que gera a nuvem sem gravar nada, e o mesmo conjunto de palavras da comparação.
- **Nenhum modelo local fica instalado.** O Ollama, quando usado, roda instalado na própria máquina, e não no Docker Compose, para usar a GPU. Na RX 6650 XT, que o ROCm não suporta oficialmente, a GPU é usada pelo backend Vulkan.
- **O Application não depende de nenhum pacote de LLM:** só conhece `ITermCloudGenerator`.
- **Cada nuvem registra o modelo que a gerou** (`CloudModel`), o que permite comparar a qualidade por modelo depois.
- **O modelo de embedding continua em aberto** ([requirements.md](../requirements.md#decisões-em-aberto)).
