# 0008. Relevância composta por score lexical e similaridade por embedding

- **Status:** Substituído por [0012](0012-composicao-da-relevancia.md)
- **Data:** 2026-11-08

## Contexto

A relevância mede o quanto um artigo trata de uma palavra-chave ([requirements.md](../requirements.md#r5-relevância)). Uma regra simples, como "1 termo da nuvem = pelo menos 10%", gera falsos positivos em massa com termos genéricos. E nem todo match exato é relevante: um "leia também" no rodapé, ou palavras ambíguas como "Apple".

## Decisão

- Cada palavra tem uma nuvem de termos com pesos ([ADR 0007](0007-nuvem-de-termos-no-worker.md)):

| Tipo de termo | Exemplo para "inflação" | Peso |
| --- | --- | --- |
| Sinônimo forte | IPCA | 0,8 |
| Relacionado | Copom, juros | 0,5 |
| Genérico | economia | 0,1 ou fora |
| Negativo (desambiguação) | para "Apple": torta, fruta | exclui |

- O score lexical considera mais que presença: a posição do termo (título > lead > corpo), a frequência e a quantidade de termos **distintos** da nuvem. Três termos diferentes valem mais que um repetido cinco vezes.
- Todo artigo recebe um embedding de título e lead, gerado na coleta por um modelo local multilíngue. A similaridade de cosseno com a descrição do tema compõe a relevância.
- O pipeline tem três passos:
  1. Um match exato da palavra no título ou no lead dá relevância alta direto.
  2. Nos demais casos, a relevância combina o score lexical ponderado e a similaridade por embedding.
  3. Opcionalmente, um LLM barato classifica os casos limítrofes como relevantes ou não.
- A relevância só é gravada para pares artigo × palavra com score a partir de 5% ([ADR 0010](0010-score-por-cursor-de-palavra.md)).

## Alternativas consideradas

- **Um termo da nuvem garante uma relevância mínima**: falsos positivos em massa com termos genéricos.
- **Só match exato**: perde artigos relevantes que usam sinônimos ou termos relacionados, e conta matches irrelevantes.

## Consequências

- Como combinar o score lexical e a similaridade segue em aberto ([requirements.md](../requirements.md#decisões-em-aberto)). O feedback 👍/👎 fornece os dados para calibrar pesos e limiar.
- O embedding usa título e lead, e não o texto inteiro, para que artigos com conteúdo parcial fiquem comparáveis aos demais.
- O embedding de todos os artigos ocupa espaço na janela de retenção: ~1 KB por artigo com 256 dimensões.
- Gravar só os pares com score a partir de 5% evita multiplicar linhas sem uso: um termo genérico passa de zero em quase todo artigo.
