# Serviços systemd

O worker, a API e o bot rodando na máquina local como units de usuário do systemd: sobem no boot, sem terminal aberto, e reiniciam sozinhos quando caem. O SQL Server e o Seq ficam no `compose.yaml` (`restart: unless-stopped`), e o Ollama é um serviço do sistema; nenhum deles é gerenciado aqui.

## Instalar e atualizar

Antes da primeira vez:

- `docker compose up -d`, com o SQL Server e o Seq de pé.
- Os user-secrets preenchidos (README da raiz). Os três processos compartilham o mesmo `UserSecretsId`.
- `loginctl enable-linger`, uma vez. Sem ele, os serviços sobem no login, não no boot. O `deploy.sh` avisa quando falta.

Depois, e a cada mudança no código, nas units, no `common.env` ou nos user-secrets:

```bash
deploy/systemd/deploy.sh
```

O script publica os três processos numa pasta de staging, aplica as migrations, para os serviços, troca a pasta e os liga de novo. Uma falha no build ou numa migration para o script antes de parar os serviços, e a versão que está rodando segue intacta. Como a migration roda antes da troca, a versão antiga roda por alguns segundos com o schema novo: uma migration que a quebre (remover ou renomear coluna) pede duas entregas.

Os serviços rodam cópias, então mudar o repositório não muda nada até o próximo deploy. Também não há volta automática: para voltar a uma versão, faça checkout dela e rode o script de novo. As migrations não são desfeitas.

## Onde fica cada coisa

| Caminho | O quê |
| --- | --- |
| `deploy/systemd/` | A fonte: units, `common.env` e o script. Edite aqui e rode o deploy |
| `~/.config/systemd/user/article-monitor-*.service` | As units instaladas |
| `~/.local/share/article-monitor/{worker,api,bot}` | Os binários publicados |
| `~/.config/article-monitor/common.env` | Configuração comum, copiada do repositório |
| `~/.config/article-monitor/secrets.env` | Os user-secrets como variáveis de ambiente, só com permissão do dono. É gerado a cada deploy: não edite |

A API escuta em `http://localhost:5081`. A `5080` é do `dotnet run`, então os dois podem rodar juntos.

## Operar

```bash
systemctl --user status 'article-monitor-*'                          # estado dos três
systemctl --user restart article-monitor-worker                       # um só; vale para start e stop
systemctl --user stop article-monitor-{worker,api,bot}                # todos, até o próximo start ou boot
systemctl --user start article-monitor-{worker,api,bot}
systemctl --user disable --now article-monitor-{worker,api,bot}       # parados e sem subir no boot; o deploy os religa
journalctl --user -u 'article-monitor-*' -f                           # saída dos processos
journalctl --user -u article-monitor-bot --since '1 hour ago'
```

Os comandos que ligam ou desligam levam os nomes, não um glob: o glob só encontra units carregadas, e o `disable` não o aceita.

- **Logs e métricas:** os completos vão para o Seq, em http://localhost:5341, com `deployment.environment.name = local-service`, que separa os serviços do `dotnet run` ([observability.md](../../docs/observability.md)). O journal guarda a saída do console e os erros de inicialização, como uma configuração inválida.
- **Queda:** `Restart=always` religa o processo 15 s depois de qualquer saída, inclusive com o SQL Server ainda subindo no boot. Um processo que cai sem parar aparece como `activating (auto-restart)` no `status`, e a causa está no journal.
- **Bot e API:** o bot depende da API (`Wants`), então ligar o bot liga a API. Parar a API não para o bot, que segue tentando chamá-la.
- **Bot duplicado:** o bot do `dotnet run` usa o mesmo token do serviço, e dois bots conectados respondem a cada comando duas vezes. Pare o serviço antes (`systemctl --user stop article-monitor-bot`) e ligue de novo no fim.
- **Prioridade:** os serviços rodam com `Nice=10`, para não disputar CPU com o uso normal da máquina.

## Remover

```bash
systemctl --user disable --now article-monitor-{worker,api,bot}
rm ~/.config/systemd/user/article-monitor-*.service
systemctl --user daemon-reload
rm -rf ~/.local/share/article-monitor ~/.config/article-monitor
```
