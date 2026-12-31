# 0019. CI/CD com GitHub Actions, imagens no GHCR e login na Azure por OIDC

- **Status:** Proposto
- **Data:** 2026-12-29

## Contexto

O ambiente da Azure ([ADR 0017](0017-ambiente-azure-container-apps.md)) recebe imagens dos três processos e as migrations do banco. O repositório é público, no GitHub.

O [deploy.sh](../../deploy/systemd/deploy.sh) local já tem duas regras:
- as migrations rodam antes de os processos pararem, então uma falha deixa a versão antiga rodando;
- o worker e o bot nunca rodam em duas instâncias ([ADR 0002](0002-tres-processos-e-um-banco.md)).

O banco só aceita conexões dos serviços da Azure, com identidade do Entra ID.

## Decisão

- **GitHub Actions.**
  - **CI:** build e todos os testes, os de integração inclusive, em todo push e pull request.
  - **Deploy:** um workflow disparado à mão, porque o ambiente só fica ligado durante os testes. Ligar e desligar o ambiente também são workflows manuais.
- **Imagens dos processos geradas pelo `dotnet publish -t:PublishContainer`**, sem Dockerfile, e publicadas no GHCR como públicas. Elas não levam segredo, e o código já é público.
- **Login na Azure por OIDC:** uma credencial federada numa identidade do Entra ID, com permissão só no resource group do ambiente e, para dar acesso, só às roles do Key Vault que o Bicep atribui. Nenhum segredo da Azure fica guardado no GitHub.
- **Migrations:** um bundle do EF Core (`dotnet ef migrations bundle`), numa imagem própria feita por um Dockerfile mínimo sobre a base chiseled, executado num Container Apps Job, dentro do ambiente.
- **Ordem do deploy.** O Bicep define a imagem dos apps, então aplicá-lo já troca o código. Por isso a migration vem antes dele:
  1. publicar as quatro imagens com a tag do commit;
  2. trocar a imagem do job de migration pela nova e executá-lo;
  3. parar o worker e o bot;
  4. aplicar o Bicep com a nova tag ([ADR 0018](0018-infraestrutura-como-codigo-bicep.md)), o que atualiza os apps e põe o job de volta em sincronia com o código;
  5. ligar os três apps, o que também liga um ambiente que estava desligado.

## Alternativas consideradas

- **Azure DevOps (Azure Pipelines):** comum em empresas que usam Microsoft, e por isso também valeria como aprendizado. Mas o código está no GitHub, e seria uma segunda plataforma, com uma service connection a mais.
- **Azure Container Registry:** integrado à Azure, mas o plano Basic cobra por mês mesmo com o ambiente parado. O GHCR é gratuito para imagens públicas.
- **Migrations pelo runner do GitHub:** o firewall do banco teria de abrir para o IP do runner a cada deploy.
- **Um comando `migrate` no worker, executado pelo job com a imagem do worker:** dispensaria o Dockerfile e a quarta imagem. Mas o deploy passaria a exigir código novo no worker, e o bundle deixa o código como está.
- **Migrations ao iniciar a aplicação (`Database.Migrate()`):** o app precisaria de permissão de DDL, e os processos poderiam disputar a mesma migration. O deploy local já as separa.

## Consequências

- **Só o job de migration tem permissão de DDL no banco.** A identidade dos apps fica com o mínimo descrito no [ADR 0017](0017-ambiente-azure-container-apps.md#consequências).
- **O bundle é gerado no build do deploy,** do mesmo commit das imagens, então banco e código não se desencontram.
- **Atualizar o worker e o bot tem um intervalo fora do ar** entre parar a revisão antiga e subir a nova, como no deploy local. Nesse intervalo o bot não responde, e a agenda do worker recupera uma coleta perdida ao subir.
- **Uma migration que falha interrompe o deploy antes de qualquer processo mudar.** A versão anterior segue rodando.
- **Um Bicep que falha deixa as revisões anteriores,** e o deploy religa o worker e o bot nelas.
- **Os testes de integração rodam no runner com Testcontainers,** contra o SQL Server 2025, não contra o Azure SQL ([ADR 0017](0017-ambiente-azure-container-apps.md#consequências)).
- **As imagens são públicas,** então qualquer pessoa pode baixá-las. Isso só é aceitável enquanto o repositório for público e nenhum segredo entrar na imagem.
