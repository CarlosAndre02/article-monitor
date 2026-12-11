# Discord

Guia de uso e configuração do bot no Discord: o que criar no Developer Portal, como preparar o servidor, todos os comandos e o que esperar quando o bot fica fora do ar. As regras por trás de cada comando estão em [bot-discord.md](features/bot-discord.md) e [canais.md](features/canais.md).

## Developer Portal

Em https://discord.com/developers/applications, uma application por ambiente: uma para desenvolvimento, outra para produção. Cada uma tem seu token, e duas instâncias com o mesmo token respondem e enviam tudo em dobro.

| Onde | O quê |
| --- | --- |
| **Bot** › Reset Token | Gera o token (`Discord:Token`). Ele aparece uma vez só. Quem tem o token controla o bot, então um token vazado se resolve gerando outro aqui |
| **Bot** › Privileged Gateway Intents | Todos desligados. O bot usa só o intent `Guilds`, e comandos e botões chegam como interações |
| **Bot** › Public Bot | Desligado, para que só o dono da application possa adicioná-la a um servidor. Se o portal recusar, primeiro troque **Installation** › Install Link para "None" |
| **OAuth2** › URL Generator | Gera o convite, com os escopos e as permissões abaixo |

### Convite

- **Escopos:** `bot` e `applications.commands`. Sem o segundo, os comandos não são registrados, e o log mostra `Commands not registered in server…`.
- **Permissões:** Ver canais, Enviar mensagens, Enviar mensagens em tópicos e Inserir links. Elas são para os canais que recebem artigos. Os comandos não precisam de nenhuma, porque a resposta a uma interação não depende da permissão do bot no canal.

O mesmo convite, montado à mão (`274877926400` é a soma das quatro permissões):

```
https://discord.com/oauth2/authorize?client_id=<application id>&scope=bot+applications.commands&permissions=274877926400
```

O application id fica em **General Information**. Convidar de novo um bot que já está no servidor só atualiza o cargo dele.

## Servidor

### Id do servidor

`Discord:GuildId` é o id do servidor onde os comandos são registrados. Para copiá-lo:

1. Configurações de usuário (a engrenagem ao lado do seu nome) › **Avançado** › ligue o **Modo desenvolvedor**.
2. Botão direito no ícone do servidor › **Copiar ID do servidor**.

Sem o Modo desenvolvedor: botão direito num canal › **Copiar link**. Em `https://discord.com/channels/<servidor>/<canal>`, o primeiro número é o do servidor.

### Quem usa cada comando

- `/palavra` e `/status` só aparecem para quem tem **Gerenciar servidor**, e `/buscar` para todos.
- O dono do servidor pode mudar isso sem mexer no código: Configurações do servidor › **Integrações** › o bot. Ali dá para liberar `/palavra` a um cargo, ou restringir `/buscar` a alguns canais. Os botões do `/palavra` conferem **Gerenciar servidor** de novo, então liberar o comando a um cargo sem essa permissão não libera os botões "Gerar agora" e "Remover".

### Canais que recebem artigos

- O bot não cria canais. Crie um canal por tema, ou uma thread, e ligue com `/palavra canal`.
- Uma categoria só para eles (ex.: "Temas") simplifica as permissões: o cargo do bot recebe as quatro permissões na categoria, e os canais sincronizados herdam.
- **Canal privado:** o cargo do bot precisa de "Ver canal" explícito nele, porque o canal nega a todos por padrão.
- **Canal só de leitura:** negar "Enviar mensagens" a `@everyone` deixa o canal só com os artigos. A permissão no cargo do bot prevalece sobre a negação de `@everyone`.
- **Threads:** as permissões vêm do canal-pai. Uma thread arquivada por inatividade volta sozinha quando o bot envia. Uma thread **trancada** não aceita o envio, e a ligação é pausada.
- **Notificações:** para ser avisado de cada artigo, ponha o canal em "Todas as mensagens" (botão direito no canal › Configurações de notificação). As mensagens do bot nunca mencionam ninguém, então não notificam quem deixou só as menções.

### Canal de operação (`#ops`)

O worker avisa nele quando algo pede ação: coleta com falha ou lacuna, conteúdo degradado, nuvem que falhou e embedding parado ([operacao.md](features/operacao.md)). Ele posta por um webhook, não pelo bot, então o bot não precisa de permissão no canal.

1. Crie o canal, de preferência privado, só para quem administra.
2. Editar canal › **Integrações** › **Webhooks** › **Novo webhook**. Dê um nome, como "article-monitor", e clique em **Copiar URL do webhook**.
3. Grave a URL no worker, sem que ela apareça no histórico do shell:

   ```bash
   read -rs URL && dotnet user-secrets set "Alerts:DiscordWebhookUrl" "$URL" --project src/ArticleMonitor.Worker; unset URL
   ```

   Fora do desenvolvimento, a variável é `Alerts__DiscordWebhookUrl`.
4. Reinicie o worker. Sem a URL, ele roda igual, e os avisos ficam só no log.

A URL é um segredo: quem a tem posta no canal. Se vazar, apague o webhook e crie outro.

## Comandos

As opções com `?` são opcionais. Toda `palavra` é escolhida por autocomplete: digite o começo, sem se preocupar com acento ou caixa.

| Comando | O que faz | Quem vê a resposta |
| --- | --- | --- |
| `/palavra add texto descricao?` | Cadastra a palavra (texto até 100 caracteres, descrição até 500). A nuvem de termos é gerada em seguida | Só quem pediu |
| `/palavra listar` | As palavras, 20 por vez, com o estado, o canal ligado e o limiar ou o motivo da pausa. Botão "Mais" | Só quem pediu |
| `/palavra nuvem palavra` | A descrição, o estado e os termos por categoria, com os pesos. Pendente ou com falha: botão "Gerar agora" | Só quem pediu |
| `/palavra remover palavra` | Remove a palavra, a nuvem, a relevância dos artigos e a ligação ao canal, depois de confirmar | Só quem pediu |
| `/palavra canal palavra canal min?` | Liga a palavra a um canal ou thread. `min` de 0 a 100; sem ele, 70 | Só quem pediu |
| `/palavra canal-remover palavra` | Desliga a palavra do canal | Só quem pediu |
| `/buscar palavra min?` | Os artigos da palavra, 5 por vez, mais recentes primeiro. `min` de 0 a 100; sem ele, 60. Botão "Mais" | Todos no canal; as falhas só quem pediu |
| `/status` | A última coleta de cada fonte (estado, há quanto tempo, novos, lacuna, conteúdo degradado), as palavras por estado e os artigos esperando embedding | Só quem pediu |

Cada artigo, no `/buscar` e nos canais, vem num bloco com o título linkado, um trecho do lead, a relevância com as partes lexical e semântica, onde cada termo apareceu, a fonte e a data no fuso de quem lê.

### Usos comuns

- **Novo tema:** `/palavra add`, alguns segundos depois `/palavra nuvem` para conferir os termos, e `/palavra canal` para receber os artigos.
- **Nuvem ruim:** a nuvem não é editada pelo Discord. Remova a palavra e cadastre de novo, com uma descrição que diga o que o tema é e o que não é.
- **Canal com artigos demais ou de menos:** `/palavra canal` no mesmo canal, com outro `min`. Muda só o limiar, sem reenviar nada.
- **Mudar o canal:** `/palavra canal` com o canal novo. Ele recebe um resumo novo, com os 10 mais relevantes.
- **Canal pausado:** corrija a causa que o `/palavra listar` mostra e rode `/palavra canal` no mesmo canal. O envio continua de onde parou.

## O que chega nos canais

- **Ao ligar:** um resumo com os 10 artigos mais relevantes já coletados, a partir do limiar. Com a palavra ainda pendente, o resumo espera a nuvem e o cálculo da relevância.
- **Depois:** cada artigo novo que passa do limiar, do mais antigo para o mais novo, cerca de um minuto depois de pontuado.
- Cada mensagem leva até 5 artigos, e a primeira de cada envio diz o que é: "**Selic** · os mais relevantes já coletados, a partir de 70%" ou "**Selic** · novos artigos a partir de 70%".
- Se o canal for apagado ou o bot perder a permissão, a ligação é pausada, e nada se perde: ligar de novo retoma de onde parou.

## Bot fora do ar

O bot pode ficar desligado por qualquer tempo sem perder nada, porque não guarda estado: o que cada canal já recebeu fica no banco, do lado da API.

**Enquanto está desligado:**

- Ele aparece offline, mas os comandos continuam visíveis, porque ficam registrados no Discord.
- Um comando ou botão usado nesse tempo falha com "O aplicativo não respondeu". O Discord não guarda a interação para depois: é preciso repetir quando o bot voltar.
- Os artigos que ficam devidos esperam no banco.

**Quando volta:**

- Registra os comandos de novo. Isso substitui os que o servidor já tinha, sem duplicar, e comandos que já existem não contam no limite diário de criação do Discord.
- Os botões de mensagens antigas voltam a funcionar, porque cada botão leva no `custom_id` tudo o que precisa.
- Os canais recebem o que ficou pendente, em ordem, até 10 artigos por canal a cada minuto. A data no rodapé é a de publicação, então um artigo atrasado não parece novo.
- Se subir antes da API, as tentativas falham, vão para o log e se repetem a cada minuto. Os comandos respondem "O article-monitor não respondeu" até a API subir.
- Depois de uma queda de rede ou da máquina suspensa, a biblioteca reconecta ao Discord sozinha.

**Uma instância por vez:** o bot ligado em duas máquinas com o mesmo token envia os artigos em dobro e responde aos comandos em dobro.

**Desligar no meio de um envio** pode repetir aquele envio, se a mensagem saiu e a confirmação não chegou à API. Nunca perde.

## Configuração do bot

| Chave | Variável de ambiente | O que é |
| --- | --- | --- |
| `Discord:Token` | `Discord__Token` | Token do bot. Segredo |
| `Discord:GuildId` | `Discord__GuildId` | Id do servidor |
| `ArticleMonitorApi:BaseUrl` | `ArticleMonitorApi__BaseUrl` | Endereço da API. HTTPS, ou HTTP só na mesma máquina |
| `ArticleMonitorApi:Key` | `ArticleMonitorApi__Key` | A mesma chave de `Api:Key` da API. Segredo |

Em desenvolvimento, as chaves vão em user-secrets ([README](../README.md#setup)). Os limiares padrão (`Search:DefaultMinRelevance` e `Channels:DefaultMinRelevance`) são da API, não do bot.

## Limites do Discord que moldam o bot

| Limite | Consequência |
| --- | --- |
| 3 s para responder a uma interação | Todo comando é adiado (defer) antes de chamar a API. Depois do adiamento, a resposta tem até 15 minutos |
| O autocomplete não pode ser adiado | O bot espera a API por até 2 s e, sem resposta, não sugere nada |
| 25 sugestões no autocomplete | Só as 25 primeiras palavras que casam com o que foi digitado |
| 4.096 caracteres por embed | O `/palavra listar` mostra 20 palavras por vez |
| 6.000 caracteres por mensagem | 5 artigos por mensagem, com cada campo cortado no seu limite |
| 100 caracteres no `custom_id` de um botão | O botão leva só ids e números, nunca texto |

## Problemas comuns

| Sintoma | Causa provável |
| --- | --- |
| O bot não sobe e lista configurações | Falta um segredo, o `GuildId` está zerado ou o endereço da API não é HTTPS |
| `Commands not registered in server…` no log | O bot não está no servidor, ou foi convidado sem `applications.commands`. Convide de novo |
| Os comandos não aparecem | Cache do aplicativo do Discord: Ctrl+R no desktop, ou feche e abra no celular |
| `/palavra` não aparece para alguém | A pessoa não tem "Gerenciar servidor", e o comando não foi liberado em Integrações |
| "O aplicativo não respondeu" | O bot está desligado |
| "O article-monitor não respondeu" | A API está fora do ar ou a chave está errada. A chave errada aparece no log como `The API refused the key` |
| Respostas ou artigos em dobro | Duas instâncias rodando com o mesmo token |
| "Essa palavra ainda não tem nuvem" | O worker não está rodando, ou a geração falhou: veja com `/palavra nuvem` |
| O resumo não chegou | A palavra ainda não terminou de ser pontuada, o bot está desconectado ou a ligação está pausada (`/palavra listar`) |
| Nenhum artigo novo no canal | O limiar está alto para o tema. Compare com `/buscar palavra min:` mais baixo |
| Nenhum alerta chega ao `#ops` | O worker roda sem `Alerts:DiscordWebhookUrl`, ou o webhook foi apagado: o log mostra `Alert … refused by Discord with status 404` |
| O worker não sobe e cita `Alerts:DiscordWebhookUrl` | O endereço não é um webhook HTTPS do Discord. Copie de novo pelo botão "Copiar URL do webhook" |
| As permissões que faltam, ao ligar | Dê ao cargo do bot as permissões listadas, no canal ou na categoria |

Os logs do bot ficam no Seq (http://localhost:5341), com `@Resource.service.name = 'article-monitor-bot'` ([observability.md](observability.md)).
