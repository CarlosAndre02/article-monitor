# 0018. Infraestrutura como código com Bicep, aplicada por deployment stack

- **Status:** Proposto
- **Data:** 2026-12-29

## Contexto

O ambiente da Azure ([ADR 0017](0017-ambiente-azure-container-apps.md)) tem cerca de dez recursos, entre eles o ambiente e os container apps, o banco, o Key Vault, as identidades e o volume do Ollama. Ele precisa ser reproduzível e destruído por inteiro sem deixar nada cobrando. O alvo é só a Azure, o objetivo é aprender a plataforma, e o Terraform já é conhecido.

## Decisão

- **Bicep**, em `deploy/azure/`, ao lado do `deploy/systemd/`.
- **Um resource group só para o ambiente.**
- **O Bicep é aplicado por deployment stack no escopo do resource group.** Um recurso que sai do código é apagado no deploy seguinte, e apagar o stack destrói o ambiente inteiro.
- **Toda mudança passa pelo `what-if` antes de ser aplicada.**
- **Os valores dos segredos nunca entram no Bicep nem no repositório.** O Bicep cria o Key Vault e as permissões, e os valores são gravados nele à parte.

## Alternativas consideradas

- **Terraform ou OpenTofu:** já conhecidos e portáveis entre nuvens. Mas a portabilidade não tem uso aqui, e o state precisaria de uma storage account criada antes de tudo e protegida à parte. O exercício ensinaria menos sobre a Azure.
- **Pulumi:** infraestrutura em C#, a linguagem do projeto. Mas também guarda state, no serviço deles ou num backend próprio, e é menos usado no mercado.
- **Scripts com a Azure CLI:** imperativos, sem `what-if` nem detecção de desvio, e destruir o ambiente por inteiro dependeria de lembrar de cada recurso.
- **Azure Developer CLI (`azd`):** orquestra o provisionamento e o deploy sobre o próprio Bicep. Pode entrar depois sem mudar esta decisão.

## Consequências

- **Não há state para guardar:** a própria Azure é o estado, e o deployment stack sabe quais recursos são dele.
- **A infraestrutura fica presa à Azure.** Outra nuvem exigiria reescrevê-la.
- **O `what-if` só lê, e o deploy cria e apaga recursos.** O `what-if` pode rodar em qualquer lugar, e o deploy só roda pela pessoa ou pelo pipeline ([ADR 0019](0019-ci-cd-github-actions.md)).
- **O Key Vault apagado fica em exclusão reversível.** Recriar o ambiente com o mesmo nome de cofre exige recuperá-lo ou expurgá-lo antes.
- **Cada recurso declara a versão de API** (`Microsoft.App/containerApps@...`). Atualizá-la é uma mudança explícita, revisada pelo `what-if`.
