# Architecture Decision Records

Cada ADR registra uma decisão de arquitetura: o contexto, o que foi decidido, as alternativas descartadas e as consequências. Os demais docs dizem como o sistema funciona; os ADRs guardam por quê.

## Quando escrever

Quando a decisão muda a estrutura do sistema, é cara de reverter e tinha uma alternativa real. A escolha de uma biblioteca pequena ou um detalhe de implementação não entram.

## Regras

- Os ADRs são a exceção à regra de não registrar estado nem histórico: cada um tem data e status e descreve o contexto em que a decisão foi tomada.
- Um ADR aceito não é reescrito. Se a decisão mudar, um ADR novo a substitui, e no antigo só o status muda, para `Substituído por NNNN`.
- Status possíveis: `Proposto` (premissa a validar), `Aceito`, `Rejeitado` e `Substituído por NNNN`.
- Um item de "Decisões em aberto" em [requirements.md](../requirements.md) vira um ADR quando é decidido.
- As análises que embasam um ADR também são datadas e ficam em [analyses/](analyses/).

## Modelo

```markdown
# NNNN. Decisão, em uma frase

- **Status:** Proposto
- **Data:** AAAA-MM-DD

## Contexto

## Decisão

## Alternativas consideradas

## Consequências
```

## Índice

| ADR | Decisão | Status |
| --- | --- | --- |
| [0001](0001-stack-dotnet-sql-server.md) | .NET 10 com SQL Server 2025 Express | Aceito |
| [0002](0002-tres-processos-e-um-banco.md) | Worker, API e bot como processos separados, com o banco entre worker e API | Aceito |
| [0003](0003-agenda-global-com-recuperacao.md) | Agenda global em horários fixos, com recuperação ao iniciar | Aceito |
| [0004](0004-fontes-como-modulos-em-um-projeto.md) | Fontes como módulos atrás de contratos, num único projeto | Aceito |
| [0005](0005-regra-de-parada-comum.md) | Regra de parada da descoberta comum a todas as fontes | Aceito |
| [0006](0006-matching-na-aplicacao.md) | Matching na aplicação, sem full-text search do banco | Aceito |
| [0007](0007-nuvem-de-termos-no-worker.md) | Nuvem de termos gerada pelo worker | Aceito |
| [0008](0008-composicao-da-relevancia.md) | Relevância composta por score lexical e similaridade por embedding | Substituído por 0012 |
| [0009](0009-provedores-do-llm.md) | Claude Haiku 5.5 como LLM padrão, com Ollama local como opção, atrás de `IChatClient` | Aceito |
| [0010](0010-score-por-cursor-de-palavra.md) | Score lexical por cursor de palavra, num serviço próprio do worker | Aceito |
| [0011](0011-embeddinggemma-local.md) | Embedding com o embeddinggemma em 256 dimensões, local pelo Ollama | Aceito |
| [0012](0012-composicao-da-relevancia.md) | Relevância como média ponderada do score lexical e da similaridade reescalada | Aceito |
| [0013](0013-bot-discord-net-e-contracts.md) | Bot com a Discord.Net, falando com a API por um projeto de contratos | Aceito |
| [0014](0014-entrega-aos-canais-pelo-bot.md) | Entrega aos canais: o bot consulta a API e confirma o que enviou | Aceito |
| [0015](0015-alertas-por-webhook-do-worker.md) | Alertas de operação: o worker posta por webhook do Discord | Aceito |
| [0016](0016-processamento-pelos-artigos-nao-expirados.md) | Score e embedding processam os artigos não expirados, e a retenção decide quais são | Aceito |
| [0017](0017-ambiente-azure-container-apps.md) | Ambiente na Azure com Container Apps e Azure SQL, ligado só durante os testes | Proposto |
| [0018](0018-infraestrutura-como-codigo-bicep.md) | Infraestrutura como código com Bicep, aplicada por deployment stack | Proposto |
| [0019](0019-ci-cd-github-actions.md) | CI/CD com GitHub Actions, imagens no GHCR e login na Azure por OIDC | Proposto |
