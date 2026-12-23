# SPEC-CAT-001 — Importação de produtos com tamanhos, estoque e fotos

Status: Aprovada (2026-12-23)
Módulo: `catalog` (com `inventory` e `files`)  ·  Fase: F2  ·  Autor: Claude, a pedido de Willian  ·  Data: 2026-12-23
Specs relacionadas: [20-nucleo.md](../20-nucleo.md) §20.4 e §20.5 (CA-CAT-01, CA-CAT-04, RN-CAT-05, RN-INV-01)

## 1. Contexto e problema
A importação atual (`POST /catalog/items/import`) lê nome, SKU, preço, unidade, categoria, código de barras e NCM. Quem vende calçado ou roupa ainda precisa abrir item por item para criar os tamanhos, lançar o estoque e subir as fotos.

Primeiro uso real: a loja MAWI Baby, com **35 modelos, 48 combinações de modelo e tamanho, 67 pares e 155 fotos**.

Muitos clientes já usam uma IA para organizar listas. O sistema deve dar o formato e as instruções prontas para isso, sem depender de nenhuma IA para funcionar.

## 2. Histórias de usuário
- Como **lojista**, quero subir um arquivo com modelos, tamanhos, estoque e fotos, para abrir a loja sem cadastrar um por um.
- Como **lojista**, quero ver o que vai acontecer antes de gravar, para corrigir erros sem sujar o cadastro.
- Como **lojista que usa IA**, quero copiar instruções prontas, para a IA devolver o arquivo no formato certo.

## 3. Formato do arquivo
CSV com `;` ou `,`, **uma linha por tamanho**. Várias linhas com o mesmo `sku` formam um produto só.

```
sku;nome;descricao;preco;custo;categoria;tamanho;cor;estoque;codigo_barras;fotos
MB05;Sandália Rosa Ovelhinha;;44,90;;Sandálias;19/20;;2;;mb05-1.jpg|mb05-2.jpg
MB05;Sandália Rosa Ovelhinha;;44,90;;Sandálias;23/24;;1;;
```

| Coluna | Obrigatória | Regra |
|---|---|---|
| `sku` (ou `modelo`) | se houver `tamanho`, `cor` ou `estoque` | identifica o produto e permite reimportar |
| `nome`, `preco` | sim | aceita `44,90`, `44.90` e `R$ 44,90` |
| `tamanho`, `cor` | não | viram os atributos "Tamanho" e "Cor" |
| `estoque` | não | saldo inicial; número maior ou igual a zero |
| `custo`, `descricao` | não | vazio não apaga o que já existe |
| `fotos` | não | nomes de arquivo separados por `\|`; a primeira é a capa |
| `unidade`, `categoria`, `codigo_barras`, `ncm`, `tipo` | não | como hoje; com tamanho, o código de barras é da variação |

## 4. Regras de negócio
- RN-CAT-07: Linhas com o mesmo SKU são o mesmo produto. Nome, categoria, descrição e fotos valem os da primeira linha em que aparecem preenchidos.
- RN-CAT-08: São criadas **só as combinações do arquivo**, nunca o produto cartesiano (19/20 azul e 23/24 rosa não geram 19/20 rosa).
- RN-CAT-09: O SKU da variação usa o valor inteiro, trocando símbolos por hífen (`MB05-19-20`). A abreviação em 3 letras da grade manual geraria `MB05-21/` tanto para 21/22 quanto para 21/24.
- RN-CAT-10: O preço do produto é o da primeira linha. Uma linha com preço diferente grava preço próprio na variação.
- RN-CAT-11: Um erro em qualquer linha rejeita **o produto inteiro**; os outros produtos são gravados. Assim nenhum modelo entra com tamanho faltando.
- RN-CAT-12: Reimportar atualiza pelo SKU e acrescenta tamanhos novos. Tamanho ausente do arquivo não é apagado nem desativado.
- RN-CAT-13: Foto citada e não enviada é **aviso**, não erro. Coluna `fotos` vazia mantém as fotos atuais; preenchida, substitui, desde que todas as citadas tenham sido enviadas.
- RN-CAT-14: Tamanho que o Excel transformou em data (`11/dez`, `12/11/2026`) é erro, com a instrução de formatar a coluna como texto.
- RN-INV-08: `estoque` só gera movimento de **saldo inicial**, e só para produto ou variação sem nenhum movimento. Nos demais casos a coluna é ignorada com aviso, para uma reimportação nunca desfazer vendas.
- RN-INV-09: Produto que já tem saldo sem tamanho não recebe tamanhos por importação (erro), porque o saldo antigo ficaria escondido.

## 5. Critérios de aceite
- CA-CAT-05: **Dado** um arquivo com 2 linhas do SKU MB05 (19/20 com 2 e 23/24 com 1), **quando** importo, **então** existe 1 produto com 2 variações, saldos 2 e 1, e SKUs `MB05-19-20` e `MB05-23-24`.
- CA-CAT-06: **Dado** tamanhos 21/22 e 21/24 no mesmo modelo, **quando** importo, **então** os SKUs das variações são diferentes.
- CA-CAT-07: **Dado** um arquivo válido, **quando** peço a prévia, **então** recebo produtos, variações, peças, avisos e erros, e **nada** é gravado.
- CA-CAT-08: **Dado** um modelo com 3 linhas e uma delas com preço inválido, **quando** importo com outros modelos válidos, **então** esse modelo não é criado, os outros são, e o relatório indica a linha e o motivo.
- CA-CAT-09: **Dado** um produto importado com saldo 2 que vendeu 1, **quando** reimporto o mesmo arquivo, **então** o saldo continua 1 e aparece o aviso.
- CA-CAT-10: **Dado** 19/20 azul e 23/24 rosa, **quando** importo, **então** existem exatamente 2 variações.
- CA-CAT-11: **Dado** um arquivo que cita 3 fotos e recebe 2, **quando** importo um produto novo, **então** ele é criado com as 2 fotos, na ordem do arquivo, e um aviso cita a que faltou.
- CA-CAT-12: **Dado** um CSV salvo pelo Excel em Windows-1252, **quando** seleciono o arquivo, **então** "Sandália" aparece com o acento certo.
- CA-CAT-13: **Dado** um nome entre aspas com `;` dentro, **quando** importo, **então** ele é lido como uma célula só.
- CA-CAT-14: **Dado** um id de foto de outra empresa, **quando** importo, **então** o produto é rejeitado e nada da outra empresa é exposto.
- CA-CAT-15: **Dado** um usuário sem permissão de estoque, **quando** importa um arquivo com `estoque`, **então** recebe 403 e nada é gravado.
- CA-CAT-16: **Dado** o arquivo da MAWI Baby, **quando** importo, **então** o resultado é 35 produtos, 48 variações e saldo total 67.
- CA-CAT-04 continua valendo: o formato antigo, sem as colunas novas, tem o mesmo resultado de hoje.

## 6. Fora do escopo
- **Vídeos de produto**: o catálogo só guarda fotos. Precisa de spec própria (a MAWI Baby tem 36 vídeos).
- Ler `.xlsx` direto, chamar uma IA de dentro do sistema, ler um arquivo `.zip`.
- Criar a conta, a senha ou as configurações da loja por arquivo.
- Alterar saldo de produto que já tem movimento: continua em Estoque → Ajuste.
- Marca, peso, dimensões e outros atributos além de tamanho e cor.

## 7. Plano técnico
### 7.1 Domínio
- `CatalogItem.AddVariant(attributes, sku, barcode, price)`: cria uma combinação só; ignora se já existir; respeita o limite de 200 variações e recusa kits. `GenerateGrid` não muda.
- `SizeOrder`: ordenar também faixas (`19/20`, `21/22`) pelo primeiro número. Hoje, sem isso, elas ficam na ordem de criação.

### 7.2 Aplicação
- Leitor de CSV próprio (aspas, `;` ou `,`), sem dependência nova. Limite atual de 10.000 linhas mantido.
- `ImportItemsCommand(Csv, DryRun, Images, Publish)`:
  - `Images`: mapa nome do arquivo → id do arquivo já enviado, sem diferenciar maiúsculas; validado por `ItemImageResolver.ValidateAsync`.
  - `Publish`: `true` cria ativo (comportamento de hoje); `false` cria como rascunho. Não altera a situação de produto existente.
- `ImportResult` ganha `DryRun`, `Variants`, `StockUnits`, `Photos`, `Warnings` (linha e mensagem) e, só na prévia, `Items` (os produtos aceitos, com tamanhos, saldo e fotos citadas). `Created`, `Updated` e `Errors` não mudam.
- `IInventoryService.SetInitialBalancesAsync(linhas)` em `Inventory.Contracts`: lança `InitialBalance` no local padrão, pula o que já tem movimento e devolve as peças lançadas. `WithMovementsAsync` diz quais já têm movimento, para a prévia mostrar os mesmos avisos da gravação. `StockRequestLine` não tem custo, então o método usa um registro próprio com custo unitário opcional.
- **Ordem e falhas:** catálogo e estoque gravam em contextos separados. Grava-se o catálogo e depois o saldo. Se o saldo falhar, o relatório avisa, e reimportar o mesmo arquivo completa sem duplicar (RN-INV-08).

### 7.3 API
| Método | Rota | Permissão | Módulo | Idempotente | Resposta |
|---|---|---|---|---|---|
| POST | `/api/v1/catalog/items/import` | `catalog.items.write`; com `estoque`, também `inventory.stock.write` | `catalog` | sim, para linhas com SKU | `ImportResult` |

Mesma rota de hoje, com campos novos opcionais. As fotos usam o envio que já existe em `files`, com finalidade `catalog_image` (até 10 MB cada).

### 7.4 Banco
Sem tabela, coluna ou migração nova.

### 7.5 Integrações e eventos
Os eventos atuais de catálogo e estoque. Nenhuma integração externa.

### 7.6 Frontend
Tela atual `/catalogo/importar`, em três passos:
1. **Arquivo:** baixar modelo · escolher o CSV · escolher as fotos (várias de uma vez) · **Copiar instruções para IA**.
2. **Conferir:** totais, lista de produtos com tamanhos e saldo, erros em vermelho, avisos em amarelo · chave "Já mostrar na loja", ligada.
3. **Resultado:** envio das fotos com progresso, depois a gravação e o relatório.

- As fotos só sobem **depois** da prévia, e só as citadas no arquivo. A falha de uma foto permite tentar de novo sem reenviar as outras.
- O arquivo é lido como UTF-8 e, se inválido, como Windows-1252.
- No celular (`xs`), a prévia usa cartões; no desktop (`lg`), tabela. Textos em i18n.

**Instruções para IA** (texto fixo copiado pelo botão):
> Transforme a lista ou as fotos que eu enviar num CSV separado por ponto e vírgula, com este cabeçalho: sku;nome;descricao;preco;custo;categoria;tamanho;cor;estoque;codigo_barras;fotos. Use uma linha por tamanho e repita o sku, o nome e o preço do produto. Crie um sku curto e único por produto. Preço com vírgula, sem R$. Em fotos, use os nomes exatos dos arquivos, separados por |. Não invente preço, tamanho, estoque nem código de barras: deixe vazio e me avise no final. Responda só com o CSV e, depois dele, a lista de dúvidas.

### 7.7 Segurança e LGPD
- O arquivo não tem dado pessoal, e a tela orienta a não incluir dados de clientes ou fornecedores ao usar uma IA.
- Fotos validadas pela assinatura do arquivo, como hoje. Isolamento por empresa coberto pela CA-CAT-14.

### 7.8 Observabilidade
Log com empresa, totais, avisos, erros e duração, sem o conteúdo do arquivo.

## 8. Plano de testes
| CA | Tipo | Onde |
|---|---|---|
| 05, 07, 08, 09, 11, 15, 16 | integração | `CatalogEndpointTests` |
| 14 | integração | `TenantIsolationSuite` |
| 06, 10, 13 | unidade | testes do Catalog |
| 12 | unidade (Vitest) | leitura do arquivo no backoffice |
| 05 + 11 | E2E | importar com fotos e abrir o produto na loja |

O nome de cada teste leva o ID do critério. O arquivo da CA-CAT-16 sai do catálogo atual e entra como dado de teste, sem as fotos.

## 9. Tarefas
- [x] F2-BE-22 Leitor de CSV, agrupamento por SKU, `AddVariant`, SKU completo e ordem das faixas
- [x] F2-BE-23 Saldo inicial pelo contrato do estoque
- [x] F2-BE-24 Prévia, fotos, rascunho e avisos na importação; `openapi.json` e cliente regenerados
- [x] F2-FE-14 Tela em três passos, fotos e instruções para IA
- [x] F2-QA-04 Testes CA-CAT-05 a 16
- [ ] F2-OP-01 Gerar o arquivo da MAWI Baby e importar na loja real

## 10. Decisões para aprovar
1. **Reimportar não mexe no estoque** de produto que já teve movimento (RN-INV-08).
2. **Erro numa linha segura o modelo inteiro**, não só o tamanho (RN-CAT-11).
3. **"Já mostrar na loja" vem ligado**, como na importação de hoje.
4. **Vídeos ficam para outra spec.**

## 11. Histórico de alterações
| Data | Versão | Mudança | Autor |
|---|---|---|---|
| 2026-12-23 | 0.1 | Primeira versão, conferida com o código atual | Claude |
| 2026-12-23 | 1.0 | Aprovada e implementada. Diferenças: `Items` na prévia; `WithMovementsAsync` no contrato do estoque; código de barras repetido rejeita o produto (RN-CAT-01, que a importação não conferia); reimportar passou a gravar nome e preço (antes o relatório dizia "atualizado" e nada era salvo); aviso do navegador ao sair durante o envio. O E2E de fotos (CA-CAT-05 + 11) foi conferido à mão, com o arquivo da MAWI Baby; falta automatizar | Claude |
