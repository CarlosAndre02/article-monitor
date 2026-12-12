# Bot do Discord

O bot leva a API para o Discord, com três comandos: `/palavra`, para cadastrar, listar, ver e remover as palavras-chave e ligar cada uma a um canal, `/buscar`, para listar os artigos de uma palavra a partir de uma relevância, e `/status`, para ver como estão a coleta e o pipeline ([operacao.md](operacao.md#3-status)). Também envia aos canais ligados os artigos de cada palavra ([canais.md](canais.md)). Ele é só um cliente da API: não guarda estado nem aplica regra de negócio.

- **Requisitos atendidos:** [R4 e R6](../requirements.md#requisitos).
- **Decisões:** [ADR 0002](../adr/0002-tres-processos-e-um-banco.md) (processo próprio, cliente da API com chave compartilhada) e [0013](../adr/0013-bot-discord-net-e-contracts.md) (Discord.Net, e o bot referencia só o `ArticleMonitor.Contracts`).
- **Guia de uso no Discord:** [discord.md](../discord.md) (Developer Portal, servidor, comandos e o bot fora do ar).
- **Rotas usadas:** as de [palavras-chave.md](palavras-chave.md), [nuvem-de-termos.md](nuvem-de-termos.md#5-nova-geração-pela-api), [busca.md](busca.md) e [canais.md](canais.md).

## 1. Conexão e registro

`DiscordBotService` (Bot/Hosting).

- O bot se conecta ao Gateway do Discord, uma conexão de saída. Roda local ou na nuvem, sem IP público nem porta aberta.
- Usa só o intent `Guilds`, que não é privilegiado. Slash commands, autocomplete e botões chegam como interações, então o intent de Message Content não é necessário.
- Os comandos são registrados no servidor configurado (`Discord:GuildId`), onde aparecem na hora. Comandos globais levam até uma hora para aparecer, e um bot de uso pessoal vive num servidor só.
- O registro acontece uma vez, no primeiro `Ready`, e substitui os comandos que o servidor tinha do bot. Os `Ready` seguintes, de reconexão, não registram de novo. Se o registro falhar (o bot fora do servidor, ou convidado sem o escopo `applications.commands`), o erro vai para o log e o próximo `Ready` tenta de novo.
- Os comandos rodam fora da conexão com o Discord (`RunMode.Async`), então uma API lenta não trava os eventos.
- Desenvolvimento e produção usam applications diferentes no Developer Portal, cada uma com seu token. Duas instâncias com o mesmo token recebem as mesmas interações e respondem em duplicidade.

### Configuração

| Chave | O que é |
| --- | --- |
| `Discord:Token` | Token do bot, do Developer Portal. Segredo |
| `Discord:GuildId` | Id do servidor onde os comandos são registrados |
| `ArticleMonitorApi:BaseUrl` | Endereço da API. HTTPS, ou HTTP só na própria máquina, porque a chave vai em toda requisição |
| `ArticleMonitorApi:Key` | A mesma chave de `Api:Key` da API. Segredo |

Sem qualquer uma delas, ou com o endereço inseguro, o bot não sobe e diz qual falta.

## 2. Comandos

`KeywordModule`, `SearchModule` e `StatusModule` (Bot/Commands).

| Comando | Quem vê | Resposta |
| --- | --- | --- |
| `/palavra add texto descricao?` | Quem pode gerenciar o servidor | Só para quem pediu |
| `/palavra listar` | Idem | Idem |
| `/palavra nuvem palavra` | Idem | Idem |
| `/palavra remover palavra` | Idem | Idem |
| `/palavra canal palavra canal min?` | Idem | Idem |
| `/palavra canal-remover palavra` | Idem | Idem |
| `/buscar palavra min?` | Todos os membros | No canal; as falhas só para quem pediu |
| `/status` | Quem pode gerenciar o servidor | Só para quem pediu |

### Permissão

- O comando `/palavra` inteiro exige a permissão **Gerenciar servidor** (`default_member_permissions`). O Discord aplica a permissão ao comando, e não a cada subcomando. Por isso, até o `listar` e o `nuvem` ficam restritos. O dono do servidor pode mudar isso em Configurações do servidor › Integrações, sem mudar o código.
- Os botões do `/palavra` conferem a permissão de novo, porque o Discord a aplica só aos comandos. Sem ela, a resposta é "Você não tem permissão para isso.".
- As respostas do `/palavra` são efêmeras: o cadastro de temas não polui o canal.
- Os resultados do `/buscar` saem no canal, para que o canal guarde o histórico do tema. Qualquer membro pode usar o botão "Mais".

### Escolha da palavra

`KeywordAutocomplete` (Bot/Commands).

- O parâmetro `palavra` é escolhido por autocomplete: o bot sugere as palavras que começam com o que foi digitado, sem diferença de acento ou caixa, até 25 (`GET /keywords?search=`).
- Uma palavra ainda sem nuvem aparece com o estado: "Selic (pendente)".
- A escolha leva o id da palavra, então o comando nunca procura a palavra pelo texto.
- O autocomplete não pode ser adiado: o Discord descarta a resposta depois de 3 segundos. O bot espera a API por até 2 segundos e, sem resposta, não sugere nada.

### `/palavra add`

- `texto` até 100 caracteres e `descricao` até 500. O Discord recusa um texto maior antes de enviar (`KeywordLimits`, iguais aos do Domain).
- Responde na hora, com a palavra pendente. A nuvem leva alguns segundos e fica visível no `/palavra nuvem`. O bot não espera por ela.
- Palavra repetida, sem diferença de acento ou caixa: "já está cadastrada". Texto inválido: a regra do campo.

### `/palavra listar`

20 por mensagem, na ordem de cadastro, com o id, o estado e o canal ligado, com o limiar ou o motivo da pausa. O botão "Mais" mostra as próximas. Com o canal, uma linha chega a cerca de 190 caracteres, e 20 cabem nos 4.096 de um embed.

### `/palavra nuvem`

- Mostra a descrição, o estado da geração e os termos por categoria (sinônimos, relacionados, genéricos e negativos), com o peso de cada positivo.
- Pronta: o modelo e quando a nuvem foi gerada. O Discord mostra o horário no fuso de quem lê.
- Pendente ou com falha: o número de tentativas, o motivo da falha e o botão "Gerar agora", que pede uma nova geração ([Nova geração](nuvem-de-termos.md#5-nova-geração-pela-api)).
- A nuvem não é editada pelo Discord. Uma nuvem ruim se resolve removendo a palavra e cadastrando de novo, com uma descrição melhor.

### `/palavra remover`

Pede confirmação antes, porque apaga também a nuvem e a relevância dos artigos ([Remoção](palavras-chave.md#3-remoção)). "Cancelar" não chama a API.

### `/palavra canal` e `canal-remover`

- `canal` liga a palavra a um canal de texto, de anúncios ou a uma thread, com `min` de 0 a 100 (%). Antes de chamar a API, o bot confere se pode ver o canal, enviar mensagens e inserir links, e diz quais permissões faltam.
- A resposta diz o limiar aplicado e que o resumo com os 10 mais relevantes chega primeiro ([Ligação](canais.md#1-ligação)).
- `canal-remover` desliga. Sem ligação: "Essa palavra não está ligada a um canal".

### `/buscar`

- `min` de 0 a 100 (%). Sem ele, vale o padrão da API, e o cabeçalho mostra qual foi: "**Selic** · relevância a partir de 60%".
- 5 artigos por mensagem, mais recentes primeiro ([busca.md](busca.md)). Cada um num embed: o título com o link, o trecho, a relevância com as partes e onde cada termo apareceu, com o campo em negrito. O nome da fonte vai no rodapé, e a data de publicação (ou de coleta) no fuso de quem lê.

  ```
  Juros sobem nos EUA: entenda os impactos sobre o dólar
  Juros americanos mais altos podem estimular a saída de recursos do Brasil…

  relevância 89% · lexical 100% · semântica 77%
  **título:** Selic, inflação · **lead:** inflação · **corpo:** Selic (2×), inflação (7×)
  G1 · hoje às 18:29
  ```
- O botão "Mais" mostra os próximos 5 numa mensagem nova e sai da mensagem anterior. Se a API falhar, ele fica, para tentar de novo.
- Palavra sem nuvem: a mensagem orienta a ver o estado com `/palavra nuvem`.

### `/status`

Também exige **Gerenciar servidor**, e a resposta é efêmera: é informação de operação. Um embed com uma linha por fonte (a última execução, há quanto tempo, os novos, lacuna e conteúdo degradado), as palavras por estado e os artigos esperando o embedding ([operacao.md](operacao.md#3-status)).

## 3. Botões

`CustomIds` e `SearchPageId` (Bot/Commands).

- Cada botão leva no `custom_id` o que o handler precisa: a palavra, o limiar e a posição da página. Por isso o bot não guarda estado entre mensagens, e um botão continua funcionando depois de reiniciar o bot.

  | Botão | `custom_id` |
  | --- | --- |
  | Mais (busca) | `search-more:{palavra}:{min %}:{after}` |
  | Mais (palavras) | `keywords-more:{after}` |
  | Gerar agora | `keyword-generate:{palavra}` |
  | Remover | `keyword-remove:{palavra}` |
  | Cancelar | `keyword-remove-cancel` |
- O `custom_id` volta numa interação e é lido como entrada, nunca como confiável. Um formato inválido responde "Esse botão não vale mais" e não chama a API.
- O "Mais" da busca leva o limiar aplicado, mesmo quando ele veio do padrão. Assim, todas as páginas usam o mesmo corte.

## 4. Chamadas à API

`ArticleMonitorApiClient` (Bot/Api).

- Toda requisição leva a chave no header `X-Api-Key` (`ApiHeaders`).
- Cada resposta vira um resultado (`ApiResult`): `Ok`, `NotFound`, `Conflict`, `Invalid` (com os campos recusados) ou `Unavailable`. O cliente nunca lança exceção por causa do HTTP, então cada comando trata cada caso.
- `Unavailable` cobre rede, timeout, circuito aberto, corpo fora do contrato e status inesperados. A resposta é "O article-monitor não respondeu". Um `401` significa chave errada e vai para o log como `Error`, com o nome da configuração.
- **Resiliência:** a padrão do `Microsoft.Extensions.Http.Resilience`, com 5 s por tentativa e 12 s no total. `POST` e `DELETE` nunca são repetidos: um cadastro enviado duas vezes responderia `409` na segunda.
- Todo comando é adiado (defer) antes de chamar a API. O Discord dá 3 segundos para responder e 15 minutos depois do adiamento.

## 5. Envio aos canais

`ChannelDeliveryService` (Bot/Delivery), um serviço em background ao lado do `DiscordBotService`. A cada minuto, conectado, ele pede à API o que cada canal deve receber, envia e confirma ([Envio](canais.md#3-envio)). Os módulos de comando não participam.

## Segurança

`DiscordText` (Bot/Presentation) e `BotModule` (Bot/Commands).

Título, trecho, palavras e termos vêm das fontes ou de pessoas: são texto não confiável. Antes de exibidos:

1. Os caracteres de controle, de direção de texto (bidi) e de largura zero são removidos. Eles poderiam fazer o texto ser lido diferente do que é.
2. Quebras de linha viram espaço: um título não abre parágrafos, listas ou citações.
3. O markdown é escapado (`` \ * _ ~ ` | < > # - [ ] ( ) ``). Assim, um título não formata a mensagem, não esconde um link atrás de outro texto (`[texto](url)`) e não monta uma menção (`<@id>`). O rodapé do embed é a exceção: o Discord o mostra como texto puro, sem markdown, link ou menção, e um escape apareceria como barra (`DiscordText.Plain`).
4. O texto é cortado no limite de cada campo, sem partir um escape ou um caractere em dois.

Além disso:

- **Toda mensagem sai com `allowed_mentions` vazio**: as respostas pelo `BotModule`, base de todos os comandos, e os envios aos canais pelo `DiscordChannelPublisher`. Um "@everyone" num título não notifica ninguém.
- O link do artigo só entra no embed se for uma URL http(s) absoluta.
- Os limites de cada campo mantêm 5 resultados abaixo dos 6.000 caracteres que o Discord aceita por mensagem. Sem isso, o Discord recusaria a mensagem inteira.

## Falhas

| Situação | Resposta |
| --- | --- |
| API fora do ar, lenta ou com a chave errada | "O article-monitor não respondeu", só para quem pediu |
| Palavra removida enquanto alguém escolhia | "Essa palavra não existe" |
| Botão com `custom_id` inválido | "Esse botão não vale mais" |
| Sem a permissão num botão do `/palavra` | "Você não tem permissão para isso." |
| Exceção inesperada num comando | "Algo deu errado", e o erro no log |
| Sem permissão no canal, ao ligar | As permissões que faltam |
| A palavra ligada a outro canal enquanto isso | "O canal dessa palavra mudou enquanto isso" |

Depois de um defer público, a primeira resposta tomaria o lugar da mensagem "pensando…", no canal. Por isso, numa falha, o bot apaga essa mensagem antes e responde só para quem pediu.
