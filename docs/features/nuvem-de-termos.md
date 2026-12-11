# Nuvem de termos

O worker gera, com um LLM, a nuvem de termos de cada palavra-chave pendente: sinônimos, termos relacionados, termos genéricos e termos negativos, com um peso para cada termo positivo. A palavra só pontua artigos depois de ter a nuvem. Uma geração que falha é tentada de novo, e uma palavra que esgotou as tentativas pode ser pedida outra vez pela API.

- **Requisitos atendidos:** [R4](../requirements.md#r4-palavras-chave).
- **Decisões:** [ADR 0007](../adr/0007-nuvem-de-termos-no-worker.md) (o worker gera a nuvem, fora da requisição) e [0009](../adr/0009-provedores-do-llm.md) (provedores e modelos). O modelo padrão vem da [comparação de modelos](../adr/analyses/modelos-nuvem-de-termos.md).
- **Modelo de domínio:** as invariantes de `Keyword`, `KeywordTerm` e `TermCloud` estão no [domain.md](../domain.md).
- **Fora do escopo:** o match retroativo, que é parte do [score lexical](score-lexical.md); a edição da nuvem; e os termos em outros idiomas: a nuvem é gerada em pt-BR.

## 1. Seleção da palavra devida

`TermCloudWorker` (Worker), `TermCloudGeneration` (Application) e `KeywordRepository` (Infrastructure).

- O worker procura palavras devidas a cada 15 segundos, num serviço separado da coleta: uma resposta lenta do LLM não atrasa a coleta, e uma palavra cadastrada começa a ser gerada logo.
- Uma palavra está devida quando está `Pending` e o seu `NextAttemptAt` já passou. O cadastro preenche `NextAttemptAt` com o horário do cadastro.
- A mais antiga sai primeiro (`NextAttemptAt`, depois `Id`). Um índice filtrado nas palavras `Pending` mantém essa busca barata.
- As palavras são geradas uma de cada vez, cada uma no seu próprio escopo de injeção de dependência. Um LLM local não gera duas respostas mais rápido do que uma.
- **A tentativa é gravada antes de chamar o LLM** (`Keyword.TryBeginAttempt`): soma uma tentativa e já marca a próxima, como se esta fosse falhar. Se o resultado se perder (o processo cai, a gravação falha sempre), a palavra ainda segue a espera e esgota as tentativas. Uma palavra nunca recebe mais de 5 chamadas por pedido.
- Uma palavra pedida de novo durante a própria geração fica para a próxima rodada, para que toda rodada termine.
- Um erro do banco, como o banco ainda indisponível logo depois do boot, fica no log, e o worker tenta de novo na próxima verificação. Como a tentativa já foi gravada, isso não repete a chamada ao LLM.

## 2. Geração

`TermCloudGenerator` e `TermCloudPrompt` (Infrastructure, `Llm/`), atrás de `ITermCloudGenerator` (Application).

- O prompt, em pt-BR, define cada categoria e a faixa de peso dela:

| Categoria | O que é | Peso |
| --- | --- | --- |
| `Synonym` | Significa o mesmo que a palavra, inclusive siglas e outras grafias | 0,7 a 1 |
| `Related` | Costuma aparecer em notícias do tema | 0,3 a 0,7 |
| `Generic` | Amplo; sozinho, indica pouco | Até 0,2 |
| `Negative` | Indica outro sentido da palavra, fora do tema | Sem peso |

- Um negativo exclui a notícia ([ADR 0008](../adr/0008-composicao-da-relevancia.md)), então o prompt diz isso ao modelo e dá um exemplo com uma palavra que não é de nenhum tema cadastrado. Sem o exemplo, modelos pequenos listam como negativo outro assunto qualquer ou partes do próprio tema (ex. "petróleo" para Petrobras).
- O prompt proíbe termos que juntam a palavra a outra (ex. "dengue-sintomas"): um modelo pequeno enche a nuvem com eles, e eles não aparecem em notícias.
- A palavra e a descrição vão entre delimitadores (`<palavra>`, `<descricao>`), e o prompt diz que são dados do usuário, nunca instrução.
- Cada provedor recebe as próprias opções (`LlmDependencyInjection.ApplyProviderDefaults`):
  - **Ollama:** sem raciocínio (thinking) e com temperatura 0,2. Os modelos locais vêm com temperatura de conversa (1,0 no Gemma), e nela um modelo pequeno escolhe palavras improváveis, que viram termos inventados.
  - **Anthropic:** esforço `low` e a temperatura padrão, porque o Haiku 5.5 recusa qualquer outro valor.
- A chave da Anthropic vem de `ANTHROPIC_API_KEY` na raiz da configuração (user-secrets ou variável de ambiente), nunca da seção `Llm`, para não acabar no `appsettings.json`. Com o provedor Anthropic e sem chave, o worker não inicia: sem a validação, cada geração falharia com `ProviderUnavailable` e gastaria as tentativas de todas as palavras.
- A resposta é pedida com JSON schema. Os termos negativos vêm numa lista à parte, sem campo de peso, então o próprio schema impede um negativo com peso.
- O limite de espera é `Llm:Timeout`, de 3 minutos por padrão. O cliente HTTP do Ollama não tem limite próprio, para que só esse valha.
- O resultado registra o provedor e o modelo, ex. `anthropic/claude-haiku-5-5`.

| Falha | Motivo registrado |
| --- | --- |
| Resposta fora do JSON pedido | `InvalidResponse` |
| Sem conexão, ou erro devolvido pelo provedor | `ProviderUnavailable` |
| Sem resposta dentro do limite, ou o limite do próprio cliente do provedor | `Timeout` |
| Qualquer outro erro | `Unexpected` |

Parar o worker cancela a geração. A tentativa já foi contada, mas fica sem motivo de falha, e a palavra volta na espera marcada no início.

## 3. Validação

`TermCloud` e `KeywordTerm` (Domain), aplicados por `TermCloudGeneration` (Application).

A resposta do LLM é tratada como entrada de fora, mesmo com schema: um modelo pequeno pode devolver pesos fora da faixa ou termos vazios.

- Cada termo passa pela mesma limpeza do texto de uma palavra: sem caracteres invisíveis, espaços simples, acentos compostos, de 1 a 100 caracteres, com pelo menos uma letra ou dígito.
- O peso de um termo positivo vai de 0 a 1 e é arredondado para 2 casas. Um termo negativo não tem peso.
- São descartados os termos repetidos, comparados sem acentos e sem diferença de caixa, e o termo igual à própria palavra, cujo match é pontuado à parte ([ADR 0008](../adr/0008-composicao-da-relevancia.md)).
- A nuvem tem no máximo 30 termos, dos quais até 5 negativos. O prompt pede até 25 positivos e até 5 negativos. Se o modelo passar disso, ficam os 5 primeiros negativos e os positivos de maior peso, sem gastar uma tentativa: um modelo pequeno erra a contagem, e uma nuvem de 31 termos ainda serve.
- A nuvem é recusada se algum termo for inválido ou se não sobrar nenhum termo positivo. A recusa conta como tentativa com `InvalidResponse`.

## 4. Gravação e mudanças de estado

`Keyword` (Domain), `KeywordRepository` e `KeywordConfiguration` (Infrastructure).

- **Nuvem válida:** a palavra fica `Ready`, com os termos, o modelo (`CloudModel`) e o horário (`CloudGeneratedAt`). `GenerationAttempts` fica com as tentativas que a nuvem levou.
- **Falha:** ver [Tentativas e espera](#tentativas-e-espera).
- Os termos ficam na tabela `KeywordTerms`, com `ON DELETE CASCADE`: remover a palavra remove a nuvem.
- O banco também garante as regras do peso com CHECK constraints, e a unicidade do termo por palavra com um índice único em `(KeywordId, ComparisonKey)`.
- **Palavra removida ou pedida de novo durante a geração:** a coluna `RowVersion` detecta a corrida, e a gravação do worker é descartada (`Stale`). O estado mais novo prevalece: a palavra continua removida, ou continua pendente com as tentativas zeradas.

## 5. Nova geração pela API

`POST /keywords/{id}/generation`. `KeywordEndpoints` (API) e `KeywordRegistry` (Application).

- Coloca a palavra em `Pending`, com as tentativas zeradas, sem motivo de falha e devida na hora. O worker a gera na próxima verificação, em até 15 segundos.
- Serve tanto para uma palavra `Failed` quanto para não esperar a próxima tentativa de uma palavra `Pending`.
- Responde `202`, com `Location` apontando para a palavra. `404` quando ela não existe. `409` quando já está `Ready`: gerar de novo descartaria a nuvem.
- A API não chama o LLM ([ADR 0007](../adr/0007-nuvem-de-termos-no-worker.md)).

## 6. Leitura

`GET /keywords/{id}`. `KeywordQueries` (Infrastructure).

- Traz a palavra com a nuvem: `terms` (termo, categoria e peso), `generationAttempts`, `failureReason`, `cloudModel` e `cloudGeneratedAt`. Categoria e motivo saem como texto.
- A listagem (`GET /keywords`) não traz os termos, para manter as páginas pequenas.

## Tentativas e espera

Regra do Domain (`Keyword.TryBeginAttempt` e `Keyword.RecordFailedAttempt`), que vale para todo motivo de falha, inclusive o provedor fora do ar. A espera conta a partir da falha. Se o resultado se perdeu, conta a partir do início da tentativa.

| Tentativa que falhou | Próxima tentativa |
| --- | --- |
| 1ª | 2 minutos depois |
| 2ª | 4 minutos depois |
| 3ª | 8 minutos depois |
| 4ª | 16 minutos depois |
| 5ª | Nenhuma: a palavra fica `Failed` |

A espera dobra a cada falha e soma 30 minutos. Isso cobre um provedor fora do ar por pouco tempo sem insistir sem fim. Depois disso, a palavra espera um pedido pela API, e a falha vira um [alerta](operacao.md#1-alertas), porque a palavra não recebe artigos até alguém pedir a geração de novo.

Se a 5ª tentativa não teve resultado gravado, a palavra vira `Failed` com `Unexpected` quando volta a ficar devida, sem chamar o LLM.

## Comparar modelos

O comando `cloud` do worker gera a nuvem com o modelo configurado e a imprime sem gravar nada. Os switches `--Llm:Provider=` e `--Llm:Model=` escolhem outro modelo. Os comandos estão no [README](../../README.md#llm).
