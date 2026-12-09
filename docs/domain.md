# Project

O modelo de domínio, compartilhado por todas as features. As regras de negócio de cada feature estão em [features/](features/).

## Camada Domain

`ArticleMonitor.Domain` é a camada mais interna e não referencia nenhum outro projeto nem pacote: só a biblioteca padrão do .NET, sem EF Core, HTTP, injeção de dependência ou logging. Por isso suas regras são testadas sem infraestrutura.

Ela tem dois tipos de objeto:

- **Entidades** (`Source`, `Article`, `CollectionRun`, `Keyword`, `ArticleKeywordScore`): têm identidade e ciclo de vida. As propriedades têm `private set` e só mudam por métodos que preservam as invariantes. Uma execução fechada não fecha de novo; a marca d'água nunca anda para trás.
- **Value objects** (`SourceKey`, `CanonicalUrl`, `UrlHash`, `ArticleHeadline`, `KeywordText`, `KeywordDescription`, `KeywordTerm`, `TermCloud`, `LexicalScore`, `TermMatch`): são imutáveis, comparados por valor e validados na criação. Não existe instância inválida.

| Objeto | Invariante |
| --- | --- |
| `SourceKey` | Minúsculas, dígitos e hífens simples, até 50 caracteres |
| `CanonicalUrl` | URL absoluta http(s), normalizada (ver [Identidade do artigo](features/coleta.md#identidade-do-artigo)), até 2.048 caracteres |
| `UrlHash` | SHA-256 da URL canônica (32 bytes), igualdade por conteúdo |
| `ArticleHeadline` | Título obrigatório; espaços colapsados; título truncado em 500 caracteres e lead em 2.000 |
| `Article` | Criado só por `Article.Collect`; sem texto, fica `LeadOnly` |
| `Source` | A marca d'água só avança |
| `CollectionRun` | Contadores só mudam por `Record*`; fecha uma única vez (`Finish`, `Abort` ou `Interrupt`) |
| `CollectionSchedule` | Pelo menos um horário; horários interpretados no fuso configurado; horários inexistentes por horário de verão são pulados |
| `KeywordText` | Sem caracteres invisíveis, espaços simples, acentos compostos (NFC); de 1 a 100 caracteres, com pelo menos uma letra ou dígito; a `ComparisonKey` é o texto sem acentos e em minúsculas (ver [Identidade da palavra](features/palavras-chave.md#identidade-da-palavra)) |
| `KeywordDescription` | Mesma limpeza do `KeywordText`; até 500 caracteres; vazia equivale a não ter descrição |
| `KeywordTerm` | Mesma limpeza e limites do `KeywordText`; um termo positivo (`Synonym`, `Related`, `Generic`) pesa de 0 a 1, com 2 casas; um `Negative` não tem peso |
| `TermCloud` | Sem termos repetidos (pela `ComparisonKey`) nem o termo igual à própria palavra; pelo menos um termo positivo; no máximo 30 termos, até 5 deles negativos (o excesso é cortado, ficando os positivos de maior peso) |
| `Keyword` | Criada só por `Keyword.Register`, já `Pending` e devida; só uma palavra `Pending` começa uma tentativa, e a tentativa conta ao começar; só uma tentativa começada recebe a nuvem (vira `Ready`) ou registra uma falha; ao fim da 5ª tentativa sem nuvem vira `Failed`; só uma palavra que não está `Ready` pode ser pedida de novo (ver [Tentativas e espera](features/nuvem-de-termos.md#tentativas-e-espera)); ao receber a nuvem, o cursor do score começa em 0 com a versão atual da regra; o cursor só avança, e só numa palavra `Ready`; `RestartScoring` o zera com uma versão nova (ver [Score lexical](features/score-lexical.md#5-reprocessamento)) |
| `LexicalScore` | De 0 a 1, com 2 casas; zero quando um termo negativo está no título ou no lead; gravável (`IsStored`) a partir de 0,05 |
| `ArticleKeywordScore` | Criado só por `ArticleKeywordScore.Record`, com um `LexicalScore` gravável; um por par artigo × palavra |

As duas formas de criação têm papéis diferentes:

- **`TryCreate`** devolve `false` para entrada inválida vinda de fora (feed, página, requisição), que é uma situação esperada.
- **`From`, `Start` e os construtores** lançam exceção, porque receber valor inválido ali é bug de quem chama.

Os construtores privados sem parâmetros marcados "Used by EF Core" existem só para o EF materializar as entidades. O mapeamento para tabelas fica na Infrastructure (`Persistence/Configurations`), e o Domain não sabe que é persistido.
