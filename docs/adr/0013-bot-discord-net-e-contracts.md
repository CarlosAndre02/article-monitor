# 0013. Bot com a Discord.Net, falando com a API por um projeto de contratos

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

O bot do Discord é cliente da API, sem regra de negócio, e só pode referenciar os DTOs dela ([ADR 0002](0002-tres-processos-e-um-banco.md)). Os DTOs ficavam dentro do projeto da API, que referencia a Infrastructure: referenciar a API levaria o bot até o banco.

O bot precisa de slash commands, autocomplete e botões, sem o intent privilegiado de Message Content ([R6](../requirements.md#r6-consulta-pelo-discord)). Em dezembro de 2026, as bibliotecas .NET para o Discord estavam assim:

| Biblioteca | Versão estável |
| --- | --- |
| Discord.Net | 3.20.2 |
| NetCord | nenhuma; 1.0.0-beta.31, com versões quase semanais |
| DSharpPlus | 4.5.2, com a API antiga; a 5.0 só em nightly |

## Decisão

- Os DTOs, o nome do header da chave e os limites de tamanho da palavra ficam num projeto **`ArticleMonitor.Contracts`**, sem nenhuma referência. A API e o bot o referenciam.
- O bot é o projeto **`ArticleMonitor.Bot`**, um Worker Service que referencia **só** o `Contracts`. Um teste de arquitetura garante isso.
- A biblioteca é a **Discord.Net 3.20.2** (`Discord.Net.WebSocket` e `Discord.Net.Interactions`): é a única estável das três e tem slash commands, autocomplete, botões e injeção de dependência prontos.
- Os módulos de comando ficam finos. Formatação, limpeza do texto e leitura dos botões ficam em funções puras, testáveis sem o Discord.

## Alternativas consideradas

- **NetCord:** API mais moderna e integrada ao host do .NET, mas em beta, com mudanças incompatíveis entre versões.
- **DSharpPlus:** a 4.x tem a API antiga de comandos, e a 5.0 não tem versão estável.
- **Bot referenciando a API:** dispensaria o projeto de contratos, mas daria ao bot acesso ao núcleo e ao banco, contra o ADR 0002.
- **DTOs duplicados no bot:** evitariam o projeto novo, mas uma mudança no contrato só apareceria em execução, e não na compilação.

## Consequências

- Uma mudança num DTO quebra a compilação do bot, e não uma chamada em produção.
- A Discord.Net usa atributos e reflection, e só descobre sozinha os módulos públicos. Os módulos do bot são internos e são registrados um a um.
- Trocar de biblioteca, por exemplo pelo NetCord quando tiver versão estável, mexe só nos módulos e no host do bot. A formatação, o cliente da API e os contratos ficam.
- A Discord.Net traz o `Discord.Net.Dave`, de criptografia de voz, como dependência transitiva. É código gerenciado e não é usado.
