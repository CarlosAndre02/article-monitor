# 0016. Score e embedding processam os artigos não expirados, e a retenção decide quais são

- **Status:** Aceito
- **Data:** 2026-12-11

## Contexto

O score e o embedding processavam só os artigos coletados dentro de `Collector:RetentionWindow`, pelo `CollectedAt`. A retenção ([R8](../requirements.md#r8-retenção)) passou a manter o texto e o embedding de um artigo relevante por uma folga além da janela, para que um reprocessamento ainda o alcance.

Com o filtro pela janela, a folga não teria efeito. Um reprocessamento apaga todos os scores da palavra e pontua de novo só dentro da janela ([Reprocessamento](../features/relevancia.md#5-reprocessamento)). Um relevante na folga perderia o score sem recuperá-lo e expiraria na passada seguinte da retenção.

## Decisão

- O score e o embedding processam os **artigos não expirados** (`ContentStatus` diferente de `Expired`), sem filtro de data.
- **A retenção é a única que decide** o que ainda é processado: ela marca o artigo como expirado quando remove o texto e o embedding.
- A retenção só julga um artigo depois que todas as palavras `Ready` o pontuaram com a regra atual. Enquanto uma palavra é pontuada pela primeira vez ou de novo, os scores dela não existem, e julgar nesse meio-tempo expiraria artigos relevantes.

## Alternativas consideradas

- **Estender o filtro do score e do embedding a `janela + folga`, pelo `CollectedAt`:** os não relevantes expirados nesse intervalo ficariam sem embedding. O lote do score para no primeiro artigo sem embedding, então o score travaria.
- **Manter o filtro pela janela e aceitar a perda:** cada recalibração apagaria o histórico além da janela, e a folga dos relevantes não serviria para nada.

## Consequências

- Uma palavra nova alcança, além da janela, os relevantes que ainda estão na folga.
- Um reprocessamento pontua de novo os relevantes da folga, e um modelo novo de embedding os embute de novo. Um relevante que cai abaixo do limiar com a regra nova expira na passada seguinte.
- Um artigo já expirado não é mais pontuado. Num reprocessamento, ele perde o score e some da busca antes de ser apagado. Como reprocessar é raro, isso foi aceito.
- Com o embedding parado, ou uma palavra presa sem pontuar, a retenção espera. O banco cresce nesse tempo, mas nada relevante se perde.
- Uma palavra que fica `Ready` durante uma passada da retenção pode não alcançar um artigo que acabou de expirar. Esse artigo já está fora da janela, onde o match retroativo não é garantido.
