# Canais por palavra

Cada palavra-chave pode ser ligada a um canal do Discord, que passa a receber sozinho os artigos dela a partir de um limiar. Ao ligar, o canal recebe um resumo com os mais relevantes já coletados; depois, cada artigo novo assim que é pontuado. A API decide o que cada canal deve receber e guarda o que já foi enviado; o bot só envia e confirma.

- **Requisitos atendidos:** [R6](../requirements.md#r6-consulta-pelo-discord).
- **Decisões:** [ADR 0014](../adr/0014-entrega-aos-canais-pelo-bot.md) (o bot consulta a API e confirma o envio) e [0002](../adr/0002-tres-processos-e-um-banco.md) (o bot é cliente da API, sem estado).
- **Features usadas:** a relevância gravada pelo worker ([relevancia.md](relevancia.md)), lida como na [busca](busca.md), e os comandos do [bot](bot-discord.md).

## 1. Ligação

`/palavra canal palavra canal min?` no bot; `PUT /keywords/{id}/channel` (`ChannelEndpoints`, API); `ChannelLinks` (Application); `KeywordChannel.Link` e `Relink` (Domain).

- **Um canal por palavra.** Um canal pode receber várias palavras.
- O canal é criado por quem administra o servidor. O bot só o liga, então não precisa da permissão de gerenciar canais. Vale um canal de texto, de anúncios, uma thread ou um post de fórum.
- **Permissões:** antes de chamar a API, o bot confere se pode ver o canal, enviar mensagens (em tópicos, numa thread) e inserir links. Se faltar alguma, a resposta diz quais. Numa thread, as permissões vêm do canal-pai.
- **Limiar:** `min` de 0 a 100 (%) no Discord, de 0 a 1 na API. Sem ele, vale `Channels:DefaultMinRelevance` (0,70), da configuração da API.
- **Ponto de partida:** a ligação guarda o artigo mais recente do banco naquele momento (`StartArticleId`; 0 sem artigos). O que veio até ele entra no resumo; o que vier depois é enviado como novo.
- A palavra pode estar pendente: o resumo espera a nuvem e o score.
- **Ligar de novo:**
  - **No mesmo canal**, muda o limiar e retoma um canal pausado, sem reenviar o que já foi.
  - **Em outro canal**, começa do zero, com um resumo novo, porque o canal novo não tem nada.
- `DELETE /keywords/{id}/channel` (`/palavra canal-remover`) desliga. Remover a palavra remove a ligação junto (`ON DELETE CASCADE`).
- A ligação aparece no `/palavra listar` (`GET /keywords`, campo `channel`): o canal e o limiar, ou o motivo da pausa.

## 2. O que cada canal deve receber

`GET /channels/deliveries`; `ChannelDelivery.ListDueAsync` (Application); `KeywordChannel.Due` (Domain); `RelevantArticleQueries` (Infrastructure).

Uma entrega por canal com algo devido, nesta ordem:

1. **Pausado:** nada.
2. **Resumo** (`Digest`), uma vez: quando a palavra já foi pontuada até o ponto de partida (`ScoredThroughArticleId ≥ StartArticleId`). Sem essa espera, uma palavra recém-cadastrada mandaria um resumo vazio. Traz os 10 mais relevantes a partir do limiar entre os artigos até o ponto de partida, do mais relevante para o menos; no empate, o mais recente primeiro. Um resumo vazio também é listado, para que confirmá-lo libere os novos.
3. **Novos** (`New`), depois do resumo: até 10 artigos a partir do limiar depois da posição de entrega, do mais antigo para o mais novo. Sem nenhum, o canal não aparece.

Cada entrega traz os artigos como na busca, o texto da palavra, o limiar e o `throughArticleId` a confirmar: o ponto de partida no resumo, o último artigo nos novos.

**Por que a posição de entrega nunca pula um artigo:** os scores de uma palavra são gravados em ordem de `ArticleId`, porque o lote do score para no primeiro artigo sem embedding ([relevancia.md](relevancia.md#3-composição-no-score)). Um artigo depois da posição ainda não pontuado aparece numa leitura seguinte, sempre depois dela.

**Custo:** os novos são um seek na chave primária `(KeywordId, ArticleId)` dos scores, a partir da posição. O resumo ordena os scores da palavra até o ponto de partida, poucas centenas de linhas, uma vez por ligação. A tabela de ligações é lida inteira, com uma linha por palavra ligada.

## 3. Envio

`ChannelDeliveryService`, `ChannelDeliveryRun` e `DiscordChannelPublisher` (Bot/Delivery); `DeliveryFormatter` (Bot/Presentation).

- A cada minuto, se estiver conectado ao Discord, o bot pede as entregas e envia cada uma. Os scores chegam em lotes depois de cada coleta, então um minuto basta, e uma passada sem nada a enviar custa uma requisição.
- Os artigos saem como no `/buscar`, 5 por mensagem, para caber nos 6.000 caracteres que o Discord aceita. A primeira mensagem diz o que são: "**Selic** · os mais relevantes já coletados, a partir de 70%" no resumo, "**Selic** · novos artigos a partir de 70%" nos novos. Toda mensagem sai sem permissão de mencionar ninguém ([Segurança](bot-discord.md#segurança)).
- Um resumo vazio não envia mensagem: só é confirmado.
- Uma passada que falha por inteiro vai para o log, e a próxima tenta de novo.

## 4. Confirmação

`POST /keywords/{id}/channel/deliveries`; `ChannelDelivery.AcknowledgeAsync` (Application); `KeywordChannel.TryCompleteDigest` e `TryAdvanceDelivery` (Domain).

- O bot confirma **depois** de enviar, com o canal, o tipo e o `throughArticleId` da entrega.
- Uma entrega não confirmada aparece de novo na passada seguinte. Se o bot cair entre enviar e confirmar, os artigos chegam duas vezes; um artigo repetido de vez em quando é melhor do que um perdido.
- **`409`** quando:
  - a palavra foi ligada a outro canal enquanto isso;
  - o resumo já foi confirmado, ou ainda não, para uma entrega de novos;
  - o artigo é anterior à posição, que nunca volta;
  - a ligação mudou entre a leitura e a gravação (`RowVersion`).

  Confirmar o mesmo artigo duas vezes não muda nada.
- **Reprocessamento:** quando a regra do score muda, os scores da palavra são apagados e refeitos ([reprocessamento](relevancia.md#5-reprocessamento)). A posição de entrega não volta junto, então nada é reenviado. Um artigo que só passou do limiar com a regra nova, e está antes da posição, não é enviado.

## 5. Pausa

`DiscordChannelPublisher` (Bot); `POST /keywords/{id}/channel/pause`; `ChannelDelivery.PauseAsync` (Application); `KeywordChannel.Pause` (Domain).

| Resposta do Discord | Motivo da pausa |
| --- | --- |
| Canal desconhecido (`10003`), ou não é um canal de mensagens | `ChannelNotFound` |
| Sem acesso (`50001`), sem permissão (`50013`) ou thread arquivada e trancada (`50083`) | `NoPermission` |
| Qualquer outra falha | Nenhum: a próxima passada tenta de novo |

- Uma recusa que só passa quando alguém muda o canal pausa a ligação, em vez de repetir o erro a cada minuto. A pausa vai para o log como `Warning`.
- O `/palavra listar` mostra o motivo, e ligar a palavra de novo, no mesmo canal, retoma de onde parou.
- A pausa leva o canal: se a palavra foi ligada a outro canal enquanto isso, a resposta é `409` e a ligação nova continua.

## Pipeline da API

A autenticação, os limites e o formato dos erros são os da API ([Pipeline da API](palavras-chave.md#pipeline-da-api)). Os campos inválidos (`channelId` zero, `minRelevance` fora de 0 a 1, `kind` ou `reason` com outro nome) respondem `400`, com o campo em `errors`. `kind` e `reason` aceitam só os nomes exatos, nem números nem outra caixa.
