# Empresas de demonstração (dados fictícios)

Para vídeos, apresentações e testes manuais. **Ambiente local apenas**: os acessos abaixo são de teste.

## Como criar
Com a infraestrutura, as migrações e a API rodando (ver `docs/RELATORIO-NOITE.md`):

```powershell
node infra/scripts/demo/seed-demo.mjs
```

Rodar de novo não duplica: uma empresa que já tem itens é pulada.

## Acessos (senha de todos: `Demo@2026`)

Painel: http://localhost:3000/login

| Empresa | Perfil | Login do proprietário | Equipe (mesma senha) |
|---|---|---|---|
| **Pizzaria Bella Napoli** | Alimentação | `demo.pizzaria@orbe.test` | `carla.caixa@orbe.test` (caixa), `rafael.garcom@orbe.test` (garçom), `lucia.cozinha@orbe.test` (cozinha) |
| **Moda Urbana Store** | Varejo | `demo.modaurbana@orbe.test` | `thiago.vendas@orbe.test` (atendente), `patricia.caixa@orbe.test` (caixa), `lucas.estoque@orbe.test` (gerente) |

## Lojas virtuais (vitrine pública)
Com o app da loja rodando (`node frontend/apps/storefront/node_modules/next/dist/bin/next dev frontend/apps/storefront --port 3001`):

- Pizzaria: http://bellanapoli.localhost:3001
- Moda Urbana: http://modaurbana.localhost:3001

Cada loja tem tema próprio, banners, vitrine de produtos com preço promocional, categorias, busca, página do produto com grade (tamanho × cor e estoque por variação), FAQ, botão do WhatsApp e as políticas (privacidade/LGPD, trocas/CDC). Também dá para **comprar de ponta a ponta**: carrinho, checkout com frete por CEP (regras de entrega já cadastradas), cupom e pagamento por **Pix** (QR Code do PSP de testes) ou **pelo WhatsApp da loja**. Para o vídeo, depois de fazer o pedido com Pix, abra o pedido no painel → **Cobrar no Pix** → **Simular pagamento (teste)**: a página de obrigado da loja muda sozinha para "Pagamento confirmado".

Frete de demonstração: Pizzaria — retirada no balcão (grátis) e entrega na região (CEP 01000-000 a 05999-999, R$ 8). Moda Urbana — PAC R$ 15,90, Sedex R$ 24,90, grátis acima de R$ 299 e retirada na loja.

## O que cada uma tem

### Pizzaria Bella Napoli
- Aparência vermelha e verde, fonte Poppins e a terminologia de alimentação ("Cardápio").
- 6 categorias e 30 itens com foto: 8 pizzas salgadas, 3 doces, 6 bebidas (com código de barras), 3 porções, 3 sobremesas e o combo "Combo Família" (kit).
- 3 grupos de complementos: tipo de massa (obrigatório), borda recheada e adicionais (pode repetir).
- Insumos com estoque, lote e validade: o molho vence em 4 dias, então aparece nos alertas.
- Estoque de bebidas e 2 fornecedores.
- Promoções "Terça da Pizza — 20% off" e "Happy hour: leve 3 cervejas, pague 2" (quinta e sexta, das 18h às 21h).
- 10 clientes com endereço, etiquetas (vip, delivery) e consentimento de marketing.

### Moda Urbana Store
- Aparência grafite e âmbar.
- 6 categorias e 12 produtos com 2 fotos cada. 7 deles têm **grade** (tamanho × cor ou numeração), somando ~90 variações com SKU derivado.
- Estoque em 2 locais (Loja e Depósito) por variação. Acessórios com código de barras EAN.
- Promoções "Leve 3 camisetas, pague 2" e "Black Friday — 30% em tênis" (loja online).
- Tabela de preço "Revenda (atacado)" para clientes com a etiqueta `revenda`, com preço por quantidade.
- 10 clientes, entre eles 2 lojistas de revenda (pessoa jurídica).

### Pedidos (as duas empresas)
- Pizzaria: 8 pedidos. Tem entrega já concluída e paga em dinheiro com troco, um em preparo pago por Pix, um pronto pago no cartão (Mesa 7), um confirmado ainda a receber, um pedido de empresa no fiado com 10% de desconto, um cancelado e um recebido aguardando.
- Loja: 5 pedidos. Vendas de balcão concluídas, um envio por transportadora com frete, um lojista com pagamento parcial e um cancelado.
- O estoque das bebidas e dos acessórios já reflete as vendas concluídas.

### Cupons
- Pizzaria: `PRIMEIRAPIZZA` (15% na 1ª compra, até R$ 20), `FRETEGRATIS` (acima de R$ 80) e `NAPOLI10` (R$ 10 acima de R$ 60, 100 usos).
- Loja: `BEMVINDO10` (10% na 1ª compra) e `BLACKFRIDAY` (20% até R$ 100, acima de R$ 150).

## Sugestões de roteiro para vídeos
1. **Cadastro e aparência**: Configurações → Aparência (trocar a cor e ver o painel mudar).
2. **Catálogo**: abrir uma pizza (fotos, complementos, dados fiscais) e uma camiseta (grade de variações).
3. **Etiquetas**: Catálogo → Etiquetas → gôndola 60×40 com o "de/por" da Calça Jeans.
4. **Estoque**: saldos por local, alertas de validade (pizzaria) e transferência Loja → Depósito (loja).
5. **Inventário pelo celular** com a câmera lendo o código de barras dos acessórios.
6. **Promoções**: o simulador mostra "leve 3 pague 2" e a tabela de revenda no preço final.
7. **Clientes**: busca por telefone em qualquer formato e importação de planilha com pré-visualização.
9. **Pix**: abra um pedido "A receber" → **Cobrar no Pix** → aparece o QR Code (abre de verdade no app do banco como Pix válido) e o contador → **Simular pagamento (teste)** → "Pagamento confirmado" e o pedido vira **Pago** sozinho. Nenhum dinheiro é movimentado (PSP de testes).
10. **Orçamento**: Vendas → Orçamentos → abrir o da "Exata" → **PDF** (com CNPJ e endereço da pizzaria) → **Converter em pedido**.
12. **Cupom**: no novo pedido, digite `FRETEGRATIS` num pedido de entrega acima de R$ 80 e veja a taxa sumir; tente com valor menor e veja a mensagem do mínimo.
11. **Painel inicial**: "Vendas hoje", ticket médio e pedidos em aberto mudam conforme você conclui e recebe pedidos.
8. **Pedido por telefone**: Vendas → Novo pedido → buscar a cliente "Ana", adicionar pizzas, entrega (o endereço dela vem preenchido), finalizar, receber em dinheiro com troco e avançar até "Concluído".
