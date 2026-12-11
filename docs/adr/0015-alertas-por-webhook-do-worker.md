# 0015. Alertas de operação: o worker posta por webhook do Discord

- **Status:** Aceito
- **Data:** 2026-12-10

## Contexto

O worker roda sozinho, e uma falha que pede ação precisa chegar a uma pessoa sem que ela abra os logs ([R9](../requirements.md#r9-operação)): uma coleta com falha ou lacuna, conteúdo degradado, uma nuvem que esgotou as tentativas e o embedding parado. Esses sinais nascem no worker. O embedding parado nem chega ao banco: é um contador de falhas seguidas na memória do `EmbeddingWorker`.

Para os canais por palavra, o [ADR 0014](0014-entrega-aos-canais-pelo-bot.md) recusou que o worker postasse por webhook, porque cada canal pediria um webhook, um segredo e a permissão de gerenciar webhooks.

## Decisão

- O worker envia cada alerta a **um webhook do Discord**, criado pela pessoa no canal de operação (`#ops`) e configurado como segredo (`Alerts:DiscordWebhookUrl`). Sem webhook, o worker roda igual, só com os logs.
- O alerta sai na hora do evento, depois de gravado o que ele descreve, com uma tentativa só. Uma falha ao postar vai para o log e nunca interrompe o trabalho que gerou o alerta.
- O `/status` do bot segue o caminho do ADR 0014: o bot pergunta à API, que lê o banco.

## Alternativas consideradas

- **O bot posta pela API, com um cursor como o dos canais:** o Discord ficaria só no bot, e um alerta nunca se perderia. Mas o estado do embedding teria de ir para o banco só para isso, a API e o bot ganhariam endpoints e uma consulta a cada minuto, e um alerta dependeria de três processos no ar em vez de um.
- **Só os logs, com alertas do coletor de logs (Seq):** dispensaria código, mas prende o aviso ao Seq, que roda local e não notifica ninguém por padrão.

## Consequências

- O worker passa a conhecer o Discord, mas só por um `POST` com o texto do alerta. Trocar o destino (e-mail, outro chat) é trocar a implementação de `IOpsAlerts`.
- A URL do webhook dá a quem a tem o poder de postar no canal. Ela fica fora do `appsettings.json`, e o cliente HTTP do webhook não registra logs, porque eles levariam a URL.
- Um alerta que falha ao postar (Discord fora, webhook apagado) se perde. O evento continua no log, e o `/status` mostra a última execução de cada fonte.
- Com a máquina desligada não há alerta, mas também não há trabalho: a coleta perdida é recuperada ao iniciar ([ADR 0003](0003-agenda-global-com-recuperacao.md)).
