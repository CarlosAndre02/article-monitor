# 0010. Score lexical por cursor de palavra, num serviço próprio do worker

- **Status:** Aceito
- **Data:** 2026-12-08

## Contexto

O score lexical ([ADR 0008](0008-composicao-da-relevancia.md)) pertence ao par artigo × palavra. Precisa ser calculado em três situações: para cada artigo novo, para os artigos já coletados quando uma palavra recebe a nuvem (match retroativo) e para todos de novo quando a regra muda ([R5](../requirements.md#r5-relevância)).

O número de pares é m × n e cresce com as fontes e as palavras. Comparar um artigo já analisado com uma palavra, porém, custa microssegundos. O custo dominante é por artigo: ler, descomprimir e analisar o texto.

As fontes são coletadas em paralelo e cada artigo é gravado na hora. O `Id` (identity) é dado antes do commit, então um `Id` maior pode ficar visível antes de um menor.

Com termos genéricos, muitos pares têm score acima de zero sem relevância nenhuma, e o banco tem meta de 1 GB ([R8](../requirements.md#r8-retenção)).

## Decisão

- O score roda num serviço próprio do worker (`ScoringWorker`), separado da coleta e da geração da nuvem.
- Cada palavra `Ready` guarda um cursor no próprio `Keyword`: o `Id` do último artigo pontuado e a versão da regra (`ScoredThroughArticleId`, `ScoringVersion`). Um artigo novo fica acima de todos os cursores, e uma palavra nova ou reiniciada começa em 0.
- Cada lote lê os artigos acima do menor cursor, analisa cada um uma vez e o pontua para todas as palavras ainda abaixo dele. Os scores e os cursores são gravados na mesma transação.
- **Assentamento:** o lote para no primeiro artigo coletado há menos de 1 minuto, para que o cursor nunca passe por cima de um `Id` menor ainda sendo gravado.
- Só os scores a partir de 5% são gravados.
- Uma versão nova da regra (`LexicalScorer.Version`) apaga os scores da palavra e zera o cursor, numa transação.
- A passada é sequencial e registra em log o tempo e as contagens.

## Alternativas consideradas

- **Score dentro da coleta (`ArticleIngestor`):** acopla a coleta ao score, e ainda seria preciso outro mecanismo para o retroativo e o reprocessamento.
- **Uma palavra por vez:** relê e reanalisa o texto de cada artigo n vezes.
- **Cursor numa tabela à parte:** a gravação de um lote perderia a proteção do `RowVersion` do `Keyword`. Um lote pontuado com uma nuvem que mudou, ou de uma palavra removida, seria gravado.
- **Marcar cada par pontuado:** guarda m × n linhas só para lembrar o que já foi feito.
- **Gravar todo score acima de zero:** um genérico como "governo" passa de zero em quase toda matéria de política e multiplica as linhas.
- **Paralelizar a análise:** no volume esperado, uma passada leva segundos. Fica para quando o log mostrar necessidade.

## Consequências

- Um artigo novo é pontuado de 1 a 2 minutos depois de gravado: o assentamento mais o intervalo de 30 s.
- Uma consulta com limiar abaixo de 5% não acha os pares que ficaram de fora.
- A edição da nuvem precisa reiniciar o score da palavra (`Keyword.RestartScoring`).
- Uma gravação descartada por corrida refaz o lote inteiro.
- O tempo de cada passada fica nos logs, não no banco. Medir por par custaria uma coluna por linha e diria pouco, porque um par leva microssegundos.
