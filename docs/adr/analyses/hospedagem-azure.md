# Avaliação: hospedagem na Azure

O que a conta gratuita da Azure comporta do article-monitor e quanto custa um ambiente ligado só durante os testes ([ADR 0017](../0017-ambiente-azure-container-apps.md)). Limites consultados em 2026-12-29; links em [Fontes](#fontes). A análise anterior de custo está em [stack-dotnet.md](stack-dotnet.md#cenários-de-custo).

## Conclusão

- **Ligado 24 h, o sistema não cabe na conta gratuita** sem ser reestruturado. Os limites que impedem são o banco, a memória da VM e o bot sempre conectado.
- **Ligado só durante os testes, cabe quase inteiro.** Com ~1,5 h por dia, o banco fica dentro da cota gratuita, e os contêineres passam pouco dela: alguns dólares por mês.
- **O crédito de US$ 200 vale por 30 dias.** Depois disso a conta precisa passar para pay-as-you-go, ou é desativada. As ofertas "Always" (Azure SQL, cota do Container Apps) continuam depois da mudança.

## O que a conta gratuita oferece

| Oferta | Limite | Validade |
| --- | --- | --- |
| Crédito | US$ 200 | 30 dias |
| VMs burstable (B1s, B2pts v2 ARM, B2ats v2 x64) | 750 h/mês de cada; 1 GiB de RAM | 12 meses |
| Azure SQL Database serverless | 100.000 vCore-segundos e 32 GB por mês, por banco | Sempre |
| Container Apps (plano Consumption) | 180.000 vCPU-segundos, 360.000 GiB-segundos e 2 milhões de requisições por mês, por assinatura | Sempre |

## Por que não cabe ligado 24 h

- **Banco:** o Azure SQL serverless só deixa de consumir a cota quando pausa, 15 minutos depois da última conexão. Os serviços do worker consultam o banco a cada 15 s a 1 min, e o bot consulta a API a cada minuto para a entrega aos canais ([ADR 0014](../0014-entrega-aos-canais-pelo-bot.md)). O banco nunca pausa: com o mínimo de 0,5 vCore, a cota acaba em ~2,3 dias (100.000 ÷ 0,5 ÷ 86.400).
- **VM:** 1 GiB não comporta o SQL Server Express, que exige 2 GB. Mesmo sem o banco, os três processos (~0,3–0,5 GB) e o Ollama com o `embeddinggemma` (~0,5–1 GB) passam do limite. E a VM só é gratuita por 12 meses.
- **Container Apps:** o bot ligado ao Gateway 24 h, com 0,25 vCPU, consome ~648.000 vCPU-segundos por mês (0,25 × 2.592.000), 3,6 vezes a cota.

### Worker em Container Apps Jobs

Um job só é cobrado enquanto executa. Com 6 execuções por dia de ~10 min, 1 vCPU e 2 GiB, o worker usaria ~108.000 vCPU-s e ~216.000 GiB-s, dentro da cota. Mas:
- o bot continua fora da cota, e a entrega aos canais continua impedindo o banco de pausar;
- cada ativação do banco custa a execução mais os 15 min até a pausa: ~750 vCore-s por execução de 10 min, ~135.000 por mês com 6 execuções, acima da cota;
- os serviços contínuos do worker (agenda, nuvem, embedding, score, retenção) teriam de virar uma execução encadeada, e a nuvem de uma palavra nova, uma execução sob demanda.

Uma biblioteca de jobs dentro do processo (Hangfire, Quartz) não muda nada disso: o processo segue ligado, e o Hangfire ainda consulta o próprio storage no banco.

## Ligado só durante os testes

Estimativa com sessões de ~1,5 h por dia, 30 dias. Os apps são cobrados por réplica em execução; parados, não consomem.

| Item | Consumo | Cota | Custo aproximado |
| --- | --- | --- | --- |
| Azure SQL, mínimo de 0,5 vCore, mais 15 min até pausar | 0,5 × 1,75 h × 3.600 × 30 ≈ 94.500 vCore-s | 100.000 | US$ 0 |
| Container Apps: bot e API com 0,25 vCPU e 0,5 GiB cada; worker e Ollama com 0,5 vCPU e 1 GiB cada | 1,5 vCPU e 3 GiB × 5.400 s × 30 ≈ 243.000 vCPU-s e 486.000 GiB-s | 180.000 e 360.000 | ~US$ 2/mês, pelo preço ativo; o ocioso é menor |
| GHCR, imagens públicas | — | — | US$ 0 |
| Key Vault, Azure Files (modelo do Ollama), logs | Volumes pequenos | — | Centavos |

- O preço do excedente do Container Apps foi estimado com US$ 0,000024 por vCPU-s e US$ 0,000003 por GiB-s, a conferir na calculadora da região escolhida.
- A memória do sidecar do Ollama é uma estimativa e deve ser medida.
- O banco aguenta ~55 h de atividade por mês. Cada sessão soma os 15 min até a pausa, e uma conexão esquecida aberta (um cliente SQL) também consome.

## Alternativas de hospedagem na Azure

| Opção | Por que não |
| --- | --- |
| VM com o `compose.yaml` de hoje | A gratuita tem 1 GiB e dura 12 meses. Uma de 4 GB custa bem mais que uma VPS equivalente, e o disco e o IP continuam cobrados com ela desligada. Repete a operação da máquina local, sem usar os serviços gerenciados |
| App Service | O *Always On*, que o bot exige, só existe do plano Basic para cima. O plano é cobrado enquanto existe, com os apps parados ou não |
| SQL Server Express em contêiner | Pede 2 GB sempre que ligado e disco persistente, que no Container Apps é o Azure Files, por rede |
| AKS | Excesso para três processos |

## Fontes

- [Azure free account](https://azure.microsoft.com/en-us/pricing/purchase-options/azure-account)
- [Azure free virtual machines](https://azure.microsoft.com/en-us/free/virtual-machines)
- [Azure SQL Database free offer](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-offer)
- [Azure Container Apps pricing](https://azure.microsoft.com/en-us/pricing/details/container-apps/)
- [Billing in Azure Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/billing)
- [Jobs in Azure Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/jobs)
- [Collect and read OpenTelemetry data in Azure Container Apps](https://learn.microsoft.com/en-us/azure/container-apps/opentelemetry-agents)
