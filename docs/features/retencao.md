# Retenção

Uma vez por dia, o worker tira o texto e o embedding dos artigos antigos e depois apaga os mais antigos de todos. Um artigo relevante para alguma palavra fica com o texto um pouco mais. Depois de expirado, ele continua aparecendo na busca e ainda pode ser entregue a um canal, até ser apagado.

- **Requisitos atendidos:** [R8](../requirements.md#r8-retenção) e o alerta do [R9](../requirements.md#r9-operação).
- **Decisões:** [ADR 0016](../adr/0016-processamento-pelos-artigos-nao-expirados.md) (o score e o embedding processam os artigos não expirados) e [0001](../adr/0001-stack-dotnet-sql-server.md) (o Express não tem SQL Server Agent, então o job roda no worker).
- **Features usadas:** os scores e os cursores do [score](score-lexical.md) e da [relevância](relevancia.md), e os [alertas](operacao.md#1-alertas).

## Configuração

Seção `Retention` do worker; `RetentionOptions` (Application) e `RetentionPolicy` (Domain).

| Chave | Padrão | O que é |
| --- | --- | --- |
| `Window` | 14 dias | Até aqui, todo artigo fica com o texto e o embedding. É também o limite da [coleta](coleta.md#regra-de-parada-da-descoberta): nada publicado antes dela é coletado |
| `RelevantGrace` | 7 dias | Quanto um artigo relevante fica com o texto depois da janela |
| `MetadataGrace` | 7 dias | Quanto um artigo expirado ainda fica no banco |
| `MinRelevance` | 0,60 | A relevância, em alguma palavra, a partir da qual o artigo é relevante |

As folgas se somam à janela. Os três cortes, contados para trás a partir de agora, ficam sempre nesta ordem:

| Corte | Valor padrão | O que acontece antes dele |
| --- | --- | --- |
| `ContentCutoff` | 14 dias | O artigo não relevante expira |
| `RelevantContentCutoff` | 21 dias | O artigo relevante expira |
| `DeletionCutoff` | 28 dias | O artigo expirado é apagado |

## 1. Quais artigos são julgados

`ArticleRetention` (Application).

- A relevância vem dos scores gravados. Por isso, um artigo só é julgado depois que **todas as palavras `Ready` o pontuaram**: só entram os artigos com `Id` até o menor cursor (`ScoredThroughArticleId`) dessas palavras.
- Uma palavra pontuada com outra versão da [regra](relevancia.md#5-reprocessamento) conta como cursor 0, porque vai ser pontuada de novo e seus scores serão apagados. Com uma palavra recém-cadastrada, um reprocessamento ou o embedding parado, a retenção espera.
- Sem palavras `Ready`, todo artigo é julgado: nenhum é relevante.
- As palavras `Pending` e `Failed` não seguram a retenção. Quando uma delas ficar `Ready`, o match retroativo alcança os artigos que ainda não expiraram.

## 2. Expiração

`ArticleRetention` (Application) e `RetentionRepository.ExpireAsync` (Infrastructure).

Um artigo não expirado e já julgado expira quando:
- foi coletado antes do `RelevantContentCutoff`; ou
- foi coletado antes do `ContentCutoff` e não tem score com relevância a partir de `MinRelevance`.

Ao expirar, o texto (`Content`) e o embedding saem, e o `ContentStatus` vira `Expired`, numa só transação. Ficam o título, o lead, a URL, as datas e os scores. A busca e a entrega aos canais continuam funcionando, porque o trecho exibido vem do lead.

- **Efeito no processamento:** um artigo expirado não é mais pontuado nem embutido ([ADR 0016](../adr/0016-processamento-pelos-artigos-nao-expirados.md)). Num reprocessamento, ele perde os scores e some da busca antes de ser apagado.
- **Palavra removida:** os scores dela saem junto. Um artigo que era relevante só por ela volta a ser julgado como os demais na passada seguinte.
- **Lotes de 1.000:** cada um é uma transação, repetida até um lote vir incompleto. Abaixo de 5.000 linhas, o SQL Server não trava a tabela inteira, e o log de transações continua pequeno. Um artigo expirado não volta a entrar num lote.
- **Invariante no banco:** a expiração é um `UPDATE` em lote, que não passa pela entidade. A check constraint `CK_Articles_ExpiredContent` recusa um artigo `Expired` com texto.

## 3. Remoção

`RetentionRepository.DeleteExpiredAsync` (Infrastructure).

- Saem, em lotes de 1.000, os artigos **já expirados** coletados antes do `DeletionCutoff`. Os scores e o embedding vão junto, por `ON DELETE CASCADE`.
- Um artigo que nunca foi julgado, porque a retenção estava esperando o score, não é apagado.
- **Deduplicação:** a coleta nunca aceita um item publicado antes da janela, e o artigo só é apagado depois das duas folgas. A diferença cobre os itens sem data de publicação.
- As posições de entrega dos canais são `Id`s sem chave estrangeira, então apagar artigos não as afeta.

## 4. Compactação

`RetentionRepository.CompactAsync` (Infrastructure).

Depois de uma passada que expirou algum artigo, roda `ALTER INDEX PK_Articles ON Articles REORGANIZE WITH (LOB_COMPACTION = ON)`.

- O texto comprimido cabe na linha, e os artigos novos entram no fim do índice, porque o `Id` é crescente. Sem compactar, o espaço que um texto apagado deixa numa página antiga não volta a ser usado.
- O `REORGANIZE` roda com a tabela em uso, funciona no Express e pode ser interrompido sem perder o que já fez.
- Apagar artigos inteiros e embeddings não precisa disso: as páginas que ficam vazias são liberadas.

## 5. Agenda e falhas

`RetentionWorker` (Worker).

- Roda ao iniciar o worker e depois a cada 24 h. O relógio de parede é conferido a cada hora, porque timers longos param de contar com a máquina suspensa.
- Rodar de novo não refaz nada, então a última passada fica só em memória, sem tabela. Reiniciar o worker roda a retenção outra vez.
- Uma falha vai para o log como `Error` e é tentada de novo na hora seguinte.
- Na 3ª falha seguida sai um [alerta](operacao.md#1-alertas), uma vez só, e a contagem zera no primeiro sucesso. A espera evita o falso alarme logo depois do boot, quando o banco pode ainda não estar no ar.
- Cada passada registra um log `Information` com os artigos expirados e apagados, o `Id` até onde julgou e o tempo.
