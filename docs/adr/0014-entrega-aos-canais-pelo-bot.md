# 0014. Entrega aos canais: o bot consulta a API e confirma o que enviou

- **Status:** Aceito
- **Data:** 2026-12-10

## Contexto

Cada palavra-chave pode ser ligada a um canal do Discord, que recebe sozinho os artigos dela a partir de um limiar ([R6](../requirements.md#r6-consulta-pelo-discord)). Alguém precisa perceber que há artigos novos, enviá-los e lembrar o que já foi enviado, para não repetir nem perder nenhum.

O bot é cliente da API, sem estado nem regra de negócio, e só o worker e a API acessam o banco ([ADR 0002](0002-tres-processos-e-um-banco.md)). Os scores chegam em lotes depois de cada coleta, a cada 4 horas, então alguns minutos de atraso não importam.

## Decisão

- A API guarda a ligação de cada palavra com o canal e a **posição de entrega**, o último artigo enviado, numa tabela própria (`KeywordChannels`). Ela decide o que cada canal deve receber (`GET /channels/deliveries`).
- O bot **consulta a API a cada minuto**, envia o que ela listou e **confirma depois de enviar** (`POST /keywords/{id}/channel/deliveries`). Uma entrega não confirmada aparece de novo.
- Uma recusa do Discord que só passa quando alguém muda o canal (canal apagado, sem permissão) **pausa a ligação** (`POST /keywords/{id}/channel/pause`), em vez de repetir o erro.

## Alternativas consideradas

- **O worker envia por webhook do Discord:** dispensaria a consulta e os endpoints de entrega. Mas o worker passaria a conhecer o Discord, e a URL de cada webhook é um segredo a mais para guardar e trocar. Criar o webhook também exige a permissão de gerenciar webhooks no canal.
- **A API avisa o bot (push):** entregaria na hora, mas o bot precisaria de um endereço que a API alcance, e ele roda sem IP público. O atraso de um minuto não faz diferença para artigos que chegam a cada 4 horas.
- **O bot guarda a posição de entrega:** dispensaria a confirmação na API, mas o bot passaria a ter estado e um banco próprio, contra o ADR 0002.
- **Confirmar antes de enviar:** nunca repetiria um artigo, mas perderia os do envio que falhasse. Para uso pessoal, um artigo repetido de vez em quando é melhor do que um perdido.

## Consequências

- O bot continua sem estado: reiniciar, ou trocar de máquina, retoma do ponto confirmado.
- Um artigo pode chegar duas vezes, quando o bot cai entre enviar e confirmar.
- Um artigo chega ao canal até um minuto depois de pontuado. Uma passada sem nada a enviar custa uma requisição à API.
- A posição de entrega só funciona porque os scores de uma palavra são gravados em ordem de artigo ([ADR 0010](0010-score-por-cursor-de-palavra.md)). Uma mudança nessa ordem precisa rever a entrega.
- Um canal pausado só volta quando a palavra é ligada de novo: o bot não sabe quando o problema foi resolvido.
