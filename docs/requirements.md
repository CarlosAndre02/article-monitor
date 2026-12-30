# Requisitos

O que o article-monitor precisa fazer e por quê. Como cada feature funciona está em [features/](features/), o modelo de domínio em [domain.md](domain.md), e as decisões de arquitetura, com as alternativas descartadas, em [adr/](adr/README.md).

## Problema

Acompanhar notícias sobre temas de interesse exige ler vários portais várias vezes ao dia. O article-monitor coleta os artigos sozinho, mede a relevância de cada um para cada palavra-chave cadastrada e permite consultar os resultados pelo Discord.

## Uso

- Uso pessoal, com volume estimado de ~1.000 artigos por dia.
- Os artigos relevantes chegam sozinhos ao canal de cada palavra, e também podem ser consultados sob demanda, por slash commands.
- Roda local ou na nuvem sem mudança de código.

## Fora do escopo

- **Texto completo no Discord**: o texto das matérias tem direitos autorais. O resultado traz link, título e um trecho curto.
- **Conteúdo atrás de paywall**: raspar esse conteúdo viola os termos de uso. Dessas fontes, só entra o que a API oficial entrega (título, resumo e lead).
- **Corte por relevância na coleta**: nenhum artigo é descartado por relevância baixa. O limiar é um parâmetro da consulta, então um limiar mal escolhido não perde dados.
- **Detecção automática de idioma**: o idioma vem da definição da fonte.

## Requisitos

### R1. Coleta

Coletar os artigos novos de cada fonte várias vezes ao dia, sem perder artigos quando a máquina passa um tempo desligada.

Critérios de aceite:
- Um horário perdido com a máquina desligada resulta em uma coleta assim que ela volta. Vários horários perdidos resultam em uma só.
- Cada execução por fonte fica registrada: status, artigos novos, motivo de parada e erros. Sem isso, um feed quebrado ou um extrator que parou de funcionar passa despercebido.
- Uma execução que pode ter perdido artigos fica marcada como possível lacuna.
- A coleta respeita o `robots.txt` e o rate limit por domínio e se identifica pelo User-Agent.
- A coleta só acessa as fontes por HTTPS e nunca acessa endereços da rede local, nem quando uma fonte redireciona para eles. As URLs vêm de fora, e uma fonte comprometida não pode usar o coletor para ler a máquina ou a rede onde ele roda.
- Uma fonte com problema não atrapalha a coleta das outras.

### R2. Fontes

- G1, nas editorias de política, economia e tecnologia, e ge, o site de esporte da Globo, nas de futebol e combate. As páginas de cobertura ao vivo (`/ao-vivo/`) e as páginas de jogo do ge (`/jogo/`) ficam de fora: são posts curtos ou placar com lance a lance, sem corpo de matéria, e o assunto também sai em matérias comuns.
- Pelo feed geral: BBC News Brasil, Brasil de Fato, Agência Pública, Meio Bit, Manual do Usuário, InfoMoney e O Antagonista. Os episódios de podcast da Agência Pública ficam de fora, porque a página é um player com notas, não uma matéria.
- O Antagonista sem o "Lado OA" (`/ladooa/`), seção de curiosidades e matérias de turismo e consumo que ocupa a maior parte do feed, e sem as páginas de vídeo (`/videos/`), que são um resumo curto de um programa cujo assunto também sai em matéria.
- As fontes avaliadas e os motivos de cada uma ter entrado ou não estão na [análise de fontes candidatas](adr/analyses/fontes-rss-candidatas.md).
- Fontes em outros idiomas, como o NYT em inglês. Fontes com paywall entram pela API oficial, com conteúdo parcial.
- Artigo com conteúdo parcial é um caso normal: ele continua consultável pelo título e pelo lead.
- Adicionar uma fonte não exige mudar as que já existem ([sources.md](sources.md)).

### R3. Identidade do artigo

O mesmo artigo é gravado uma vez, mesmo quando aparece em mais de um feed ou com parâmetros de rastreamento (`utm_*`) diferentes.

### R4. Palavras-chave

Critérios de aceite:
- Ao cadastrar uma palavra, o sistema gera a nuvem de termos dela: sinônimos, termos relacionados e termos negativos, cada um com um peso.
- A palavra pode ter uma descrição do tema, opcional, que dá contexto à nuvem e à relevância.
- Duas palavras iguais sem acentos e sem diferença de caixa ("Inflação" e "inflacao") são a mesma palavra, e a segunda é recusada.
- Remover uma palavra remove tudo o que foi gerado a partir dela: nuvem, relevância e feedback.
- A nuvem pode ser vista pelo Discord. Uma nuvem ruim se resolve removendo a palavra e cadastrando de novo, com uma descrição melhor.
- A ambiguidade de siglas ("IA" e o verbo "ia") se resolve com termos negativos, gerados pelo LLM junto com a nuvem. A descrição da palavra é o que orienta o modelo a separar os sentidos.
- A palavra e a descrição vindas do Discord são normalizadas e validadas antes de serem gravadas. Os termos e pesos vindos do LLM passam pela mesma validação.
- Para fontes em mais de um idioma, a nuvem inclui termos em cada idioma monitorado.

### R5. Relevância

Critérios de aceite:
- A relevância pertence ao par artigo × palavra-chave, não ao artigo.
- Cada resultado explica a relevância com o score lexical, a parte semântica e os termos que deram match, com onde cada um apareceu (título, lead ou corpo) e o número de ocorrências. Exemplo: "relevância 65% · lexical 70% · semântica 60% · título: IPCA · lead: juros · corpo: IPCA (3×), Copom (2×)".
- Uma palavra nova é avaliada também contra os artigos já coletados (match retroativo).
- Mudar o algoritmo de score ou editar a nuvem de uma palavra permite reprocessar os artigos.
- Um termo genérico ou um link de "leia também" no rodapé não basta para uma relevância alta.

### R6. Consulta pelo Discord

| Comando | O que faz |
| --- | --- |
| `/palavra add` | Cadastra uma palavra-chave e gera sua nuvem |
| `/palavra listar` | Lista as palavras cadastradas |
| `/palavra remover` | Remove uma palavra, com sua nuvem, relevância e feedback |
| `/palavra nuvem` | Mostra os termos e pesos da nuvem e pede uma nova geração quando ela falhou |
| `/palavra canal <palavra> <canal> min:<relevância>` | Liga a palavra a um canal, que passa a receber os artigos dela a partir do limiar. Sem `min`, vale o limiar padrão dos canais |
| `/palavra canal-remover <palavra>` | Para de enviar os artigos da palavra |
| `/buscar <palavra> min:<relevância>` | Lista os artigos a partir do limiar, mais recentes primeiro. Sem `min`, vale o limiar padrão |

Critérios de aceite:
- Cada resultado traz link, título, relevância, termos que deram match com onde apareceram e um trecho curto.
- Os comandos funcionam sem o intent privilegiado de Message Content.
- Os nomes dos comandos não conflitam com os de outros bots no mesmo servidor. O Discord separa os comandos de cada bot, e dois `/buscar` aparecem lado a lado, cada um com o ícone do seu bot.
- Título e trecho vêm das fontes sem tratamento, então são texto não confiável. Antes de exibidos, o markdown é escapado e os caracteres de controle e de direção de texto (bidi) são removidos, e as mensagens saem com `allowed_mentions` vazio. Sem isso, uma matéria poderia mencionar `@everyone`, esconder um link atrás de outro texto ou embaralhar a mensagem.

Critérios de aceite do envio aos canais:
- Uma palavra vai para no máximo um canal; um canal pode receber várias palavras. Os canais são criados por quem administra o servidor, e o bot só os liga.
- Ao ligar, o canal recebe um resumo com os 10 mais relevantes já coletados, a partir do limiar. Depois, cada artigo novo, sem esperar alguém consultar.
- Nenhum artigo a partir do limiar fica sem ser enviado. Um artigo pode chegar duas vezes se o bot cair no meio de um envio.
- Mudar o limiar não reenvia o que já foi; ligar a palavra a outro canal começa do zero, com um resumo novo.
- Um canal apagado ou sem permissão deixa de receber, com o motivo visível no `/palavra listar`, até a palavra ser ligada de novo.

O Discord foi escolhido porque canais e threads organizam o histórico por tema, e slash commands e embeds cobrem a interação. O Telegram não tem canais para essa organização. No WhatsApp, a API oficial é voltada a empresas, e as bibliotecas não oficiais arriscam banimento.

### R7. Feedback

- Os resultados do `/buscar` têm botões 👍/👎. Botões, e não reações, porque chegam ao bot como interação.
- O feedback é guardado para recalibrar pesos e limiar com dados reais.

### R8. Retenção

O banco ocupa no máximo 1 GB. O bot existe para os artigos do momento, e o histórico do que foi enviado fica no próprio canal do Discord. Por isso nenhum artigo fica para sempre, nem os relevantes. A retenção é por tempo, contado da coleta, e não pelos "N últimos registros", porque as fontes têm volumes muito diferentes.

| Idade | Artigo relevante para nenhuma palavra | Artigo relevante (relevância a partir do limiar em alguma palavra) |
| --- | --- | --- |
| Até a janela (14 dias) | Texto, embedding e metadados | Texto, embedding e metadados |
| Até a folga dos relevantes (+7 dias) | Só metadados e scores | Texto, embedding e metadados |
| Até a folga dos metadados (+7 dias) | Só metadados e scores | Só metadados e scores |
| Depois | Apagado | Apagado |

Cada fase tem um motivo:
- **Janela:** um histórico pequeno, onde uma palavra nova encontra artigos já coletados (match retroativo).
- **Folga dos relevantes:** um reprocessamento, que é raro, ainda alcança os relevantes um pouco mais antigos.
- **Folga dos metadados:** o artigo ainda aparece na busca e ainda pode ser entregue a um canal.

Critérios de aceite:
- Um artigo só tem a relevância julgada depois que todas as palavras com nuvem o pontuaram. Uma palavra nova ou um reprocessamento não fazem um artigo relevante expirar.
- Um artigo que era relevante só por uma palavra removida volta à regra dos demais.
- A deduplicação não perde artigos: a coleta nunca aceita um item publicado antes da janela, e o artigo só é apagado depois das duas folgas.
- As durações e o limiar de relevância vêm de configuração.
- A estimativa de tamanho por artigo está em [analyses/stack-dotnet.md](adr/analyses/stack-dotnet.md#armazenamento).

### R9. Operação

O worker roda sozinho, sem ninguém acompanhando. Um problema precisa ser percebido sem que alguém vá procurá-lo.

Critérios de aceite:
- Os logs sobrevivem ao fim do processo, e os de uma execução são encontrados a partir da linha dela em `CollectionRuns` ([observability.md](observability.md)).
- Uma falha que pede ação chega a uma pessoa sem que ela abra os logs: execução com falha ou possível lacuna, conteúdo degradado, robots.txt inacessível, nuvem de termos que esgotou as tentativas, embedding parado, com um aviso quando ele volta, e retenção que falha seguidamente. O aviso vai por webhook do Discord e leva a fonte e os contadores, nunca título ou trecho de matéria, que são texto não confiável (R6).
- Um alerta que não consegue ser enviado fica no log e não interrompe a coleta nem o resto do worker.
- O `/status` do Discord mostra, a quem administra o servidor, a última execução de cada fonte, as palavras por estado e os artigos esperando o embedding.
- Sem webhook configurado, o worker roda normalmente, sem avisos.
- Na nuvem, um worker parado também gera aviso. Só um verificador externo, que estranha a falta de sinal do worker, consegue isso. Rodando local, a máquina desligada é o caso normal, e a recuperação ao iniciar já cobre a coleta perdida.

## Métricas

| Métrica | Onde observar | Meta |
| --- | --- | --- |
| Execuções com falha ou possível lacuna | Tabela `CollectionRuns` | A definir com dados reais |
| Artigos sem texto extraído (fallback ou `LeadOnly`) | Alerta de conteúdo degradado no log e no `#ops`; `DegradedContent` em `CollectionRuns` | Abaixo de `ContentAlertRate` |
| Tamanho do banco | SQL Server | Até 1 GB |
| Proporção de 👍 nos resultados do `/buscar` | Feedback gravado | A definir com dados reais |

## Decisões em aberto

Cada uma vira um [ADR](adr/README.md) quando for decidida.

- Destino dos logs e das métricas no ambiente da Azure ([ADR 0017](adr/0017-ambiente-azure-container-apps.md)).
- Fontes e feeds além do G1.
