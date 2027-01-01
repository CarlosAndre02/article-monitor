# Azure

Guia do ambiente da Azure: como criá-lo do zero, ligar e desligar entre as sessões de teste e destruí-lo. As decisões estão nos ADRs [0017](adr/0017-ambiente-azure-container-apps.md) (o ambiente), [0018](adr/0018-infraestrutura-como-codigo-bicep.md) (o Bicep) e [0019](adr/0019-ci-cd-github-actions.md) (o pipeline). A infraestrutura está em [deploy/azure/](../deploy/azure/).

Os comandos que criam, mudam ou apagam recursos são rodados pela pessoa ou pelo pipeline. O `what-if` só lê.

## Topologia

```mermaid
flowchart LR
  subgraph github[GitHub]
    ghcr[(GHCR<br/>imagens públicas)]
  end
  subgraph rg[Resource group rg-article-monitor]
    subgraph cae[Container Apps environment, sem VNet]
      bot[article-monitor-bot]
      api[article-monitor-api<br/>ingress interno]
      subgraph workerReplica[réplica do worker]
        worker[article-monitor-worker]
        ollama[sidecar Ollama]
      end
      migrate[job article-monitor-migrate<br/>manual]
    end
    kv[(Key Vault)]
    sql[(Azure SQL<br/>oferta gratuita)]
    files[(Azure Files<br/>modelo do Ollama)]
    appi[Application Insights<br/>+ Log Analytics]
  end
  discord[Discord<br/>Gateway e webhook]
  external[Fontes de notícias<br/>e Anthropic]

  ghcr -- pull --> cae
  bot -- HTTPS + X-Api-Key --> api
  bot --> discord
  api --> sql
  worker --> sql
  migrate -- DDL --> sql
  worker -- localhost:11434 --> ollama
  ollama --- files
  worker --> external
  worker -- alertas --> discord
  kv -. segredos .-> cae
  cae -. logs por OpenTelemetry .-> appi
```

- **Uma réplica** por app, nunca duas: o mesmo token do Discord responderia duas vezes, e o worker não divide as fontes entre instâncias.
- **Sem senhas:** cada processo e o job têm a sua managed identity. Com ela, os apps leem os segredos do Key Vault e entram no banco, que só aceita login pelo Entra.
- **Rede:** a API só é alcançável de dentro do ambiente. O banco aceita só os serviços da Azure, e tudo o que sai para a internet (Discord, fontes, Anthropic) é conexão de saída.
- **Ollama:** roda na mesma réplica do worker e baixa o `embeddinggemma` para o Azure Files na primeira vez. Nas seguintes, o modelo já está lá.
- **Fora do resource group:** o budget, na assinatura, e as imagens, no GHCR.

## Antes do primeiro deploy

- **Conta:** `az login`, com a assinatura certa como padrão (`az account show`).
- **CLI:** a extensão do Container Apps, que os scripts usam: `az extension add --name containerapp --upgrade`.
- **Providers** da assinatura, uma vez só. Uma assinatura só cria recursos dos serviços registrados nela; sem o registro, o deploy falha com `MissingSubscriptionRegistration`. Registrar não custa nada, e repetir não muda nada:

  ```bash
  for provider in Microsoft.App Microsoft.OperationalInsights Microsoft.Insights Microsoft.Sql Microsoft.KeyVault \
    Microsoft.Storage Microsoft.ManagedIdentity Microsoft.Consumption; do az provider register --namespace "$provider"; done
  ```

- **Discord:** uma application só para a Azure, com o próprio token, porque o ambiente roda junto com o local ([discord.md](discord.md#developer-portal)). Num servidor de testes à parte, os comandos dos dois bots não aparecem duplicados.
- **Orçamento:** o [budget](#orçamento) da assinatura.
- **Imagens:** o workflow *Images* (*Actions → Images → Run workflow*) publica as quatro (`api`, `bot`, `worker` e `migrate`) no GHCR, com o commit como tag. Um pacote novo do GHCR nasce privado, e o Container Apps baixa as imagens sem credencial: na primeira vez, cada um dos quatro vira público em *Package settings → Change visibility*.

## Variáveis

O [main.bicepparam](../deploy/azure/main.bicepparam) lê tudo o que identifica uma pessoa ou um deploy do ambiente, para que nada disso fique no repositório.

| Variável | O quê |
| --- | --- |
| `AZURE_OPERATOR_OBJECT_ID` | Object id da sua conta no Entra: `az ad signed-in-user show --query id -o tsv` |
| `AZURE_OPERATOR_LOGIN` | Seu login (UPN): `az ad signed-in-user show --query userPrincipalName -o tsv` |
| `IMAGE_REPOSITORY_PREFIX` | Registro e dono das imagens, em minúsculas: `ghcr.io/<owner>` |
| `IMAGE_TAG` | Tag das imagens deste deploy: o commit que o pipeline gerou |
| `DISCORD_GUILD_ID` | Id do servidor de testes do Discord |
| `DEPLOY_APPS` | `false` só no primeiro deploy (abaixo). Sem ela, `true` |

Os comandos e os scripts abaixo também usam os nomes do resource group e do deployment stack, que não mudam entre os deploys:

```bash
export RG=rg-article-monitor STACK=article-monitor
```

## Deploy

O deploy de um commit é o workflow *Deploy* ([Pipeline](#pipeline)). À mão, ele fica para criar o ambiente e para conferir uma mudança no Bicep antes do push.

O Bicep é aplicado como deployment stack. Um recurso que sai do código é apagado no deploy seguinte.

```bash
az deployment group what-if -g "$RG" --template-file deploy/azure/main.bicep --parameters deploy/azure/main.bicepparam
az stack group create -n "$STACK" -g "$RG" --template-file deploy/azure/main.bicep \
  --parameters deploy/azure/main.bicepparam --action-on-unmanage deleteAll --deny-settings-mode none
```

O `what-if` compara com o que existe, sem saber o que o stack apagaria. Um recurso removido do código não aparece nele.

## Orçamento

Um budget mensal na assinatura, com alertas por e-mail em 50% e 100% do gasto real e em 100% da previsão do mês. É o aviso de que o ambiente ficou ligado além do previsto: depois da cota gratuita, os apps ligados custam ~US$ 4 por dia. O budget só avisa, sem parar nada, e os custos chegam a ele com horas de atraso.

Ele fica fora do stack do ambiente, para continuar valendo depois de um `az stack group delete`. Roda uma vez, e de novo só para mudar o valor ou o e-mail:

```bash
BUDGET_AMOUNT=<valor> BUDGET_EMAIL=<e-mail> az deployment sub create -l <região> \
  --template-file deploy/azure/budget.bicep --parameters deploy/azure/budget.bicepparam
```

O valor é na moeda de cobrança da conta: numa conta cobrada em reais, `5` são R$ 5.

O alerta de anomalia complementa o budget: avisa de um dia fora do padrão de gasto, mesmo abaixo do valor. É criado no portal, em *Cost Management → Cost alerts → Add → Anomaly*, com escopo na assinatura. Como ele compara com o histórico de gasto, numa conta nova demora semanas para servir.

## Criar do zero

Os apps leem os segredos do Key Vault já na criação, e o banco só conhece as identidades depois do script de usuários. Por isso o primeiro deploy vem em duas etapas.

Todas as etapas podem ser repetidas, menos uma: a 2 num ambiente que já tem os apps os apaga, porque o stack apaga o que sai do código. Repetir a 3 cria uma versão nova do segredo; os apps só a leem ao reiniciar. Repetir a 5 roda só as migrations pendentes.

1. **Resource group**, numa região que aceite servidores SQL novos. O Azure SQL restringe regiões por assinatura, e o deploy só descobre a restrição no meio, com `RegionDoesNotAllowProvisioning`. Para conferir antes:

   ```bash
   az rest --method get --query "{status:status, reason:reason}" --url \
     "https://management.azure.com/subscriptions/$(az account show --query id -o tsv)/providers/Microsoft.Sql/locations/<região>/capabilities?api-version=2023-08-01"
   ```

   `Available` aceita. `Visible`, com um `reason`, recusa. Depois: `az group create -n "$RG" -l <região>`.
2. **Infraestrutura sem os apps:** o [deploy](#deploy) com `DEPLOY_APPS=false`. Cria as identidades, o Key Vault, o banco, o ambiente e o job de migration.
3. **Segredos no Key Vault**, cujo nome sai do deploy:

   | Segredo | Valor |
   | --- | --- |
   | `api-key` | Chave compartilhada entre a API e o bot, com 32 caracteres ou mais: `openssl rand -base64 48` |
   | `discord-token` | Token da application da Azure |
   | `anthropic-api-key` | Chave da Anthropic |
   | `alerts-webhook-url` | Webhook do canal `#ops` do servidor de testes |

   ```bash
   VAULT=$(az stack group show -n "$STACK" -g "$RG" --query outputs.keyVaultName.value -o tsv)
   read -rs VALUE && az keyvault secret set --vault-name "$VAULT" --name api-key --value "$VALUE" > /dev/null
   ```

   Um `read -rs` por segredo. Ele mantém o valor fora do histórico do shell.
4. **Usuários do banco.** O [database-users.sql](../deploy/azure/database-users.sql) cria os usuários das identidades, com o mínimo que cada uma precisa. Ele roda pela sua conta, que é a administradora, e o firewall do banco só aceita os serviços da Azure, então seu IP entra só durante o script:

   ```bash
   SERVER=$(az stack group show -n "$STACK" -g "$RG" --query outputs.sqlServerFqdn.value -o tsv)
   MY_IP=$(curl -s https://api.ipify.org)
   az sql server firewall-rule create -g "$RG" -s "${SERVER%%.*}" -n operator \
     --start-ip-address "$MY_IP" --end-ip-address "$MY_IP"
   sqlcmd -S "$SERVER" -d article-monitor --authentication-method ActiveDirectoryDefault \
     -i deploy/azure/database-users.sql
   az sql server firewall-rule delete -g "$RG" -s "${SERVER%%.*}" -n operator
   ```

   O `sqlcmd` é o go-sqlcmd, que entra com o login do `az`. A regra de firewall não é do stack, então ela fica até ser apagada. Uma conexão aberta impede o banco de pausar e consome a cota gratuita.
5. **Primeira migration:** `deploy/azure/migrate.sh "$IMAGE_REPOSITORY_PREFIX/article-monitor-migrate:$IMAGE_TAG"`. O script executa o job, espera o fim e falha se a migration falhar. A saída do bundle fica na tabela `ContainerAppConsoleLogs_CL` do Log Analytics.
6. **Usuários de novo:** o script é idempotente, e o `ALTER` do worker em `Articles` só pode ser concedido depois que a tabela existe.
7. **Apps:** o [deploy](#deploy) sem `DEPLOY_APPS`.
8. **Pipeline:** a identidade e o environment do GitHub ([Pipeline](#pipeline)). Daí em diante, os deploys são pelo workflow.

## Pipeline

| Workflow | Quando | O quê |
| --- | --- | --- |
| [CI](../.github/workflows/ci.yml) | Todo push e pull request | Build e as suítes de teste, as de integração inclusive |
| [Images](../.github/workflows/images.yml) | À mão, e chamado pelo Deploy | As quatro imagens do commit no GHCR |
| [Deploy](../.github/workflows/deploy.yml) | À mão | Imagens, migration, worker e bot parados, Bicep, os três apps ligados ([ADR 0019](adr/0019-ci-cd-github-actions.md)). Uma falha depois de parar os apps os liga de novo, na versão anterior |
| [Environment](../.github/workflows/environment.yml) | À mão, e todo dia às 03:17 de Brasília | [Liga ou desliga](#ligar-e-desligar) os três apps. O agendamento só desliga |

O Deploy e o Environment nunca rodam ao mesmo tempo: o segundo espera o primeiro acabar.

O desligamento noturno limita um ambiente esquecido ligado a um dia de custo, porque o budget só avisa. Antes de a identidade existir, ou com o ambiente destruído, ele termina sem fazer nada. O GitHub pode começar um agendamento com horas de atraso; se começar depois das 08:00 de Brasília, ele também termina sem fazer nada, para não derrubar uma sessão de testes. Num repositório público, o GitHub desativa um agendamento depois de 60 dias sem atividade no repositório e avisa por e-mail; ele volta em *Actions → Environment → Enable workflow*.

**Identidade.** Os workflows entram na Azure por OIDC, com uma managed identity que confia nos tokens do environment `azure` deste repositório. O subject do token pode vir no formato imutável, com os ids numéricos do dono e do repositório (`repo:<dono>@<id>/<repo>@<id>`), para que um repositório recriado com o mesmo nome não herde a confiança. Por isso o prefixo vem da API do GitHub, e não do nome. Nenhuma senha da Azure fica no GitHub. A identidade fica no resource group, mas fora do stack, para não ser apagada por ele. Ela pode tudo no resource group, menos dar acesso: só pode atribuir as duas roles do Key Vault que o Bicep atribui.

```bash
REPO=$(gh repo view --json nameWithOwner -q .nameWithOwner)
SUBJECT="$(gh api "repos/${REPO}/actions/oidc/customization/sub" -q .sub_claim_prefix):environment:azure"
echo "$SUBJECT"    # repo:<dono>[@<id>]/<repo>[@<id>]:environment:azure
az identity create -g "$RG" -n id-article-monitor-github -o none
az identity federated-credential create -g "$RG" --identity-name id-article-monitor-github -n github-azure \
  --issuer https://token.actions.githubusercontent.com --subject "$SUBJECT" \
  --audiences api://AzureADTokenExchange -o none
PRINCIPAL=$(az identity show -g "$RG" -n id-article-monitor-github --query principalId -o tsv)
SCOPE=$(az group show -n "$RG" --query id -o tsv)
az role assignment create --assignee-object-id "$PRINCIPAL" --assignee-principal-type ServicePrincipal \
  --role Contributor --scope "$SCOPE" -o none
# Key Vault Secrets User e Key Vault Secrets Officer, os ids do key-vault.bicep.
ROLES='4633458b-17de-408a-b874-0445c86b69e6, b86a8fe4-44ce-4948-aee5-eccb2c155cd7'
az role assignment create --assignee-object-id "$PRINCIPAL" --assignee-principal-type ServicePrincipal \
  --role "Role Based Access Control Administrator" --scope "$SCOPE" -o none --condition-version 2.0 --condition \
  "((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$ROLES})) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$ROLES}))"
```

**Environment `azure` do GitHub.** Guarda os valores dos workflows e só aceita deploy da `main`. Todos são secrets, mesmo os que não são segredo: os logs de um repositório público são públicos, e o GitHub só mascara secrets.

```bash
gh api -X PUT "repos/$REPO/environments/azure" -F 'deployment_branch_policy[protected_branches]=false' \
  -F 'deployment_branch_policy[custom_branch_policies]=true' > /dev/null
gh api -X POST "repos/$REPO/environments/azure/deployment-branch-policies" -f name=main > /dev/null
gh secret set AZURE_CLIENT_ID --env azure \
  --body "$(az identity show -g "$RG" -n id-article-monitor-github --query clientId -o tsv)"
gh secret set AZURE_TENANT_ID --env azure --body "$(az account show --query tenantId -o tsv)"
gh secret set AZURE_SUBSCRIPTION_ID --env azure --body "$(az account show --query id -o tsv)"
gh secret set AZURE_OPERATOR_OBJECT_ID --env azure --body "$AZURE_OPERATOR_OBJECT_ID"
gh secret set AZURE_OPERATOR_LOGIN --env azure --body "$AZURE_OPERATOR_LOGIN"
gh secret set DISCORD_GUILD_ID --env azure --body "$DISCORD_GUILD_ID"
```

## Ligar e desligar

Fora das sessões de teste, os três apps ficam parados. Um app parado não tem réplica e não é cobrado, e o banco pausa sozinho 15 minutos depois da última conexão.

Pelo workflow *Environment*, ou à mão:

```bash
deploy/azure/apps.sh stop       # bot, worker e API, nessa ordem
deploy/azure/apps.sh start      # API, worker e bot
```

O script espera cada app chegar ao estado pedido e pula o que já está nele. A CLI não tem um comando para parar um container app, então ele chama a API direto. Ao subir, o worker recupera a coleta perdida ([ADR 0003](adr/0003-agenda-global-com-recuperacao.md)). Os feeds de alto volume podem ter descartado itens enquanto o ambiente estava parado.

## Destruir

```bash
az stack group delete -n "$STACK" -g "$RG" --action-on-unmanage deleteAll --yes
az keyvault purge --name "$VAULT"
```

A identidade do pipeline e o resource group não são do stack e ficam. Um `az group delete -n "$RG"` apaga os dois, e um ambiente novo precisa da [identidade](#pipeline) de novo.

O Log Analytics apagado também fica em exclusão reversível, por 14 dias. Recriado no mesmo resource group e na mesma região, ele é recuperado; em outra região, o nome fica bloqueado. Para mudar de região, apague-o de vez antes do stack: `az monitor log-analytics workspace delete -g "$RG" -n log-article-monitor --force true --yes`.

O Key Vault apagado fica em exclusão reversível por 7 dias. Recriar o ambiente no mesmo resource group, que gera o mesmo nome de cofre, exige o `purge` antes, ou recuperar o cofre e os segredos com `az keyvault recover`.
