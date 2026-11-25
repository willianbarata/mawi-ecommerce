# 00 — Visão do Produto

Status: Rascunho v0.1 · 2026-11-24

## 1. Problema

Pequenos negócios brasileiros usam 3 a 6 ferramentas desconectadas (um app de cardápio, uma
maquininha, uma planilha de estoque, um caderno de agenda, um emissor de nota, WhatsApp pessoal).
Resultado: estoque que não bate, cliente esquecido, retrabalho, nota fiscal atrasada e nenhuma visão
de lucro. As soluções completas (ERPs) são caras, difíceis e não foram pensadas para o celular.

## 2. Proposta

**Uma plataforma única, white label, que se monta conforme o negócio.** O cliente escolhe o segmento
no cadastro ("sou uma pizzaria", "sou uma oficina") e recebe um sistema já configurado: módulos certos
ligados, termos certos ("paciente", "tutor", "aluno"), campos certos (placa do carro, raça do pet,
grau da lente) e telas otimizadas para celular.

Para **você (revendedor/dono da plataforma)**: um único código, uma única infraestrutura, implantação
em minutos, cobrança recorrente por módulo.

## 3. Quem usa

| Persona | Contexto | O que precisa |
|---|---|---|
| **Dono da plataforma (super admin)** | Você e sua equipe | Criar clientes, planos, cobrar, dar suporte, ver métricas |
| **Revendedor/parceiro** (fase 2) | Agências que revendem com a marca delas | Painel próprio de clientes, marca própria |
| **Dono do negócio (tenant owner)** | Comerciante, dono de clínica | Visão geral, financeiro, configuração, relatórios no celular |
| **Gerente** | Loja/restaurante maior | Estoque, equipe, caixa, aprovações |
| **Operador** | Caixa, garçom, atendente, recepcionista, técnico, profissional, cozinha, entregador | Tela simples e rápida para uma tarefa |
| **Cliente final** | Consumidor do negócio | Comprar, pedir, agendar, acompanhar a OS, pagar via Pix |

## 4. Princípios do produto (não negociáveis)

1. **Mobile-first.** Toda tela de operação funciona bem em um celular de 360px. Desktop é a expansão, não o contrário.
2. **Configuração, não customização.** Nenhum cliente recebe código exclusivo. Diferenças entre segmentos
   são resolvidas com perfis, campos personalizados, terminologia e módulos.
3. **Um cadastro, vários canais.** Produto, cliente e estoque são únicos: PDV, loja online, cardápio,
   OS e agenda leem a mesma base.
4. **Brasil de verdade.** Pix em primeiro lugar, NF-e/NFC-e/NFS-e, CPF/CNPJ, CEP, WhatsApp, parcelamento,
   fiado, reforma tributária (IBS/CBS).
5. **Começa simples, cresce junto.** Onboarding em menos de 15 minutos até a primeira venda/pedido/agendamento.
6. **Seguro por padrão.** Isolamento entre clientes testado automaticamente, LGPD, auditoria.

## 5. Modelo de negócio (proposta inicial — validar com o mercado)

Cobrança mensal recorrente (Pix Automático, cartão ou boleto), por **plano base + módulos**.

| Plano | Inclui | Faixa sugerida |
|---|---|---|
| **Essencial** | Núcleo + 1 módulo comercial + 2 usuários + 1 unidade | R$ 79–129/mês |
| **Profissional** | Núcleo + 3 módulos + 5 usuários + CRM básico | R$ 179–249/mês |
| **Completo** | Todos os módulos + 15 usuários + 2 unidades | R$ 349–499/mês |
| **Adicionais** | Usuário extra, unidade extra, notas fiscais acima da franquia, WhatsApp, domínio próprio | Por uso |

Receitas complementares: taxa de implantação/migração, treinamento, split de pagamento (taxa sobre
transações via PSP parceiro), revenda white label para agências.

**Custos variáveis a considerar:** emissão fiscal (API por nota), WhatsApp Cloud API (por conversa),
PSP (por transação), armazenamento de arquivos, SMS.

## 6. Diferenciais

- Perfis prontos por segmento (mais de 200 tipos de negócio mapeados em [01](01-segmentos-perfis.md)).
- Estoque único entre PDV, e-commerce e cardápio.
- **Ativo do cliente** genérico (veículo, aparelho, pet, imóvel, equipamento) com histórico completo.
- Link público para tudo: loja, cardápio, agenda, aprovação de orçamento, acompanhamento de OS/pedido.
- White label completo: logo, cores, domínio, e-mails e mensagens com a marca do cliente.

## 7. Fora do escopo (decisão consciente)

- ERP industrial (MRP, chão de fábrica).
- Prontuário eletrônico médico certificado (SBIS/CFM), TISS/faturamento de convênios: só uma **ficha de
  atendimento simples** e anamnese no início (ver [32](32-agendamento.md)).
- Sistemas de laboratório (LIS), imagem (RIS/PACS), gestão escolar acadêmica completa (diário, boletim oficial).
- Contabilidade (a plataforma **exporta** dados para o contador; não faz escrituração).
- Folha de pagamento.

## 8. Métricas de sucesso

| Métrica | Meta inicial |
|---|---|
| Tempo de onboarding até a 1ª transação | < 15 min |
| Clientes ativos após 90 dias (retenção) | > 85% |
| Tempo médio de resposta da API (p95) | < 300 ms |
| Disponibilidade mensal | ≥ 99,5% |
| Incidentes de vazamento entre tenants | **0** |
| NPS dos clientes | ≥ 50 |
