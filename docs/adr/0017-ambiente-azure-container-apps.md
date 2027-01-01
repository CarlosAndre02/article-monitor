# 0017. Ambiente na Azure com Container Apps e Azure SQL, ligado só durante os testes

- **Status:** Proposto
- **Data:** 2026-12-29

## Contexto

O sistema roda continuamente na máquina local: os três processos como units do systemd ([deploy/systemd](../../deploy/systemd/)) e o SQL Server, o Seq e o Ollama ao lado deles. O objetivo de um ambiente na nuvem é o aprendizado: operar o sistema com as práticas de uma produção profissional (infraestrutura como código, CI/CD, identidade gerenciada, segredos fora da máquina) com custo próximo de zero e sem reestruturar o sistema.

A conta gratuita da Azure não sustenta o sistema ligado 24 h ([análise](analyses/hospedagem-azure.md)):
- o Azure SQL gratuito só para de consumir a cota quando pausa, e as consultas periódicas do worker e da entrega aos canais nunca o deixam pausar;
- a VM gratuita tem 1 GiB de RAM, menos que o SQL Server exige, e só vale por 12 meses;
- o bot ligado ao Gateway estoura sozinho a cota mensal do Container Apps.

Ligado só durante as sessões de teste, o banco cabe na cota, e os contêineres passam pouco dela.

## Decisão

- **O ambiente contínuo continua sendo a máquina local.** O da Azure é ligado só durante as sessões de teste e fica parado fora delas.
- **Container Apps, no plano Consumption, num ambiente sem VNet.** Um container app por processo, como no [ADR 0002](0002-tres-processos-e-um-banco.md):
  - **bot:** sem ingress.
  - **api:** ingress interno, alcançável só de dentro do ambiente. O bot a chama pelo nome interno.
  - **worker:** sem ingress, com o Ollama como sidecar, então o endpoint continua `localhost:11434`. O modelo fica num volume do Azure Files e só é baixado na primeira subida.
  - **Worker e bot têm exatamente uma réplica** (mínimo e máximo 1).
- **O worker continua um processo contínuo**, com os serviços de hoje. Nada vira Container Apps Jobs.
- **Banco: Azure SQL Database serverless, pela oferta gratuita.** Quando a cota acaba, o banco pausa até o mês seguinte, nunca cobra o excedente.
  - Só autenticação pelo Entra ID: os apps entram com managed identity, e a autenticação do SQL fica desligada.
  - O acesso público fica restrito aos serviços da Azure, sem private endpoint.
- **Segredos no Key Vault:** token do Discord, chave da API, chave da Anthropic e URL do webhook. Os apps os leem com managed identity e os recebem como variáveis de ambiente, como no systemd.
- **Logs no Application Insights, pelo agente OpenTelemetry gerenciado do Container Apps.** O ambiente injeta o endpoint do agente, e os processos continuam exportando por OTLP, sem mudar o código. As métricas da aplicação ficam sem destino na Azure, porque o Application Insights não as aceita por esse caminho.

## Alternativas consideradas

- **Uma VM com o `compose.yaml` de hoje:** quase nada mudaria. Mas a VM gratuita não comporta o SQL Server, uma de 4 GB custa bem mais que uma VPS equivalente e continua cobrando disco e IP desligada. E seria a operação da máquina local em outro lugar, sem os serviços gerenciados que motivam o ambiente.
- **Worker em Container Apps Jobs, para caber na cota ligado 24 h:** só o worker caberia. O bot estouraria a cota sozinho, a entrega aos canais seguiria impedindo o banco de pausar, e os serviços do worker teriam de virar execuções encadeadas, com a nuvem de termos disparada sob demanda.
- **App Service:** o *Always On*, que o bot exige, só existe em plano pago, e o plano é cobrado enquanto existe, com os apps parados ou não.
- **SQL Server Express num contêiner:** manteria o mesmo motor do desenvolvimento, mas pede 2 GB sempre que ligado e disco persistente, que no Container Apps é o Azure Files, por rede.
- **Seq como mais um container app:** igual ao local e com as métricas. Mas precisa de disco persistente e de ~1 GB a mais enquanto ligado, e não ensina nada da Azure.
- **Exportador do Azure Monitor no código:** levaria logs e métricas ao Application Insights, ao custo de uma dependência nova e de um caminho de exportação só para a Azure.

## Consequências

- **O código não muda de estrutura.** Mudam a configuração (connection string com `Authentication=Active Directory Managed Identity` e endpoints) e as propriedades de contêiner dos projetos. O `EnableRetryOnFailure` já segura a primeira conexão enquanto o banco retoma.
- **Permissões da identidade do worker no banco:** além de ler e gravar dados, ela precisa de `VIEW DATABASE STATE`, para a métrica de tamanho do banco, e de `ALTER` em `Articles`, para o `REORGANIZE` da retenção.
- **O ambiente da Azure usa uma application própria do Discord**, porque roda ao mesmo tempo que a local, e duas instâncias com o mesmo token respondem em dobro. Num servidor de testes à parte, os comandos dos dois bots não aparecem duplicados.
- **Os dados são separados dos locais.** Ao ligar, a recuperação da agenda coleta o que foi perdido ([ADR 0003](0003-agenda-global-com-recuperacao.md)). Os feeds de alto volume podem ter descartado itens enquanto o ambiente estava parado.
- **O banco aguenta ~55 h de atividade por mês.** Cada sessão soma 15 min até a pausa, e uma conexão esquecida aberta também consome a cota. Esgotada a cota, o ambiente fica sem banco até o mês seguinte.
- **O motor do banco difere do dos testes,** que rodam contra o SQL Server 2025 em contêiner. Uma migration incompatível com o Azure SQL só aparece no deploy.
- **O verificador externo de worker parado ([R9](../requirements.md#r9-operação)) não se aplica:** parar o ambiente é o normal.
- **Um deploy cria uma revisão nova antes de desativar a antiga.** No worker e no bot, que não podem ter duas instâncias, o deploy para a antiga antes de subir a nova ([ADR 0019](0019-ci-cd-github-actions.md)).
- **Na Azure, o que as métricas da aplicação mostravam vem das métricas da plataforma:** CPU e memória por réplica, do Container Apps, e espaço usado, do Azure SQL. Ficam sem equivalente as chamadas HTTP por host, os eventos do Polly e o GC, que seguem visíveis no Seq local.
- **O ambiente injeta o endpoint do agente, o protocolo (gRPC, o único que ele aceita) e os atributos do app,** mas não num contêiner que define variáveis `OTEL_*` próprias: os logs desse contêiner nunca saem dele. Por isso os apps da Azure não definem nenhuma. O agente ainda está em preview.
- **Um orçamento com alerta no Cost Management** é o aviso de que o ambiente ficou ligado além do previsto.
