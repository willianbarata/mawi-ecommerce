# 11 — Convenções de Código e Glossário

Status: Rascunho v0.1 · 2026-11-24

## 1. Idioma

- **Código, banco, API e commits: inglês.** Documentação, textos de tela e mensagens: **português (pt-BR)**.
- Termos sem tradução boa ficam em português no código e entram no glossário: `Cpf`, `Cnpj`, `Pix`, `Nfe`, `Nfce`, `Nfse`, `Cfop`, `Ncm`, `Cest`.

## 2. Glossário (linguagem ubíqua PT → EN)

| Português | Código | Observação |
|---|---|---|
| Cliente contratante (assinante do SaaS) | `Tenant` | Conta do negócio na plataforma |
| Unidade / filial / loja | `Establishment` | Tem CNPJ, endereço e horários próprios |
| Perfil de negócio | `BusinessProfile` | Preset por segmento |
| Usuário | `User` | Pessoa que acessa o backoffice/apps |
| Papel / permissão | `Role` / `Permission` | |
| Cliente (do negócio) | `Customer` | Termo exibido varia por perfil (paciente, tutor, aluno) |
| Ativo do cliente | `CustomerAsset` | Veículo, aparelho, pet, imóvel, equipamento |
| Produto / serviço | `CatalogItem` (`ItemType.Product/Service/Kit`) | |
| Variação (grade) | `Variant` | Combinação de atributos (P/Azul) |
| Complemento / adicional | `ModifierGroup` / `Modifier` | Borda, bacon extra, sabores |
| Ficha técnica | `Recipe` | Insumos consumidos por produto vendido |
| Tabela de preço | `PriceList` | Varejo, atacado, delivery, cliente específico |
| Estoque / depósito | `StockLocation` | |
| Movimento de estoque | `StockMovement` | |
| Pedido / venda | `Order` | Agregado único para todos os canais (`SalesChannel`) |
| Orçamento | `Quote` | Vira `Order` ou `ServiceOrder` |
| Cobrança | `Charge` | Pix, cartão, boleto |
| Pagamento (forma) | `PaymentMethod` | |
| Nota fiscal | `FiscalDocument` (`Nfe`, `Nfce`, `Nfse`) | |
| Conta a receber / pagar | `Receivable` / `Payable` | |
| Caixa (PDV) | `CashRegister` / `CashSession` | Sessão = abertura até fechamento |
| Sangria / suprimento | `CashWithdrawal` / `CashDeposit` | |
| Comanda | `Tab` | |
| Mesa | `Table` | |
| Praça de produção | `ProductionStation` | Cozinha, bar, forno de pizza |
| Tela da cozinha | `KitchenDisplay` (KDS) | |
| Agendamento | `Appointment` | |
| Profissional | `Professional` | Termo exibido varia por perfil |
| Recurso (sala, quadra, máquina) | `Resource` | |
| Pacote de sessões | `ServicePackage` / `PackageBalance` | |
| Ordem de serviço | `ServiceOrder` | |
| Técnico | `Technician` | É um `Professional` com papel técnico |
| Checklist | `Checklist` / `ChecklistTemplate` | |
| Garantia | `Warranty` | |
| Contrato de manutenção | `MaintenanceContract` | |
| Oportunidade (funil) | `Deal` / `Pipeline` / `Stage` | |
| Fidelidade / cashback | `LoyaltyProgram` / `LoyaltyLedger` | |
| Vitrine (site público) | `Storefront` | |
| Entregador | `Courier` | |
| Taxa de entrega | `DeliveryFee` | |

## 3. Backend (.NET)

- Namespaces: `Orbe.Modules.<Modulo>.<Camada>.<Funcionalidade>` (organização por funcionalidade/*vertical slice* dentro de Application: `Products/Create/CreateProductCommand.cs`, `...Handler.cs`, `...Validator.cs`).
- `sealed` por padrão; `record` para comandos, consultas, DTOs e eventos.
- IDs fortemente tipados: `readonly record struct ProductId(Guid Value)`.
- Nada de `DateTime.Now`: usar `IClock` (testável). Armazenar UTC; exibir em `America/Sao_Paulo` ou no fuso da unidade.
- Dinheiro: `decimal` + `Money` VO. Arredondamento `MidpointRounding.AwayFromZero`, 2 casas no total, até 4 no preço unitário.
- Quantidade: `decimal(18,3)` (kg, m, L). Unidade de medida sempre junto.
- `async` até o fim, com `CancellationToken` em todos os métodos de I/O.
- `Nullable` habilitado, `TreatWarningsAsErrors` no CI, analisadores (.NET analyzers + StyleCop/Roslynator), `.editorconfig` único.
- Logs estruturados: `logger.LogInformation("Order {OrderId} placed for tenant {TenantId}", ...)`. **Nunca** logar CPF completo, cartão, senha ou token.

## 4. Banco (PostgreSQL)

- `snake_case` para tabelas e colunas, tabelas no plural: `catalog.products`, `sales.order_items`.
- Colunas padrão: `id uuid pk`, `tenant_id uuid not null`, `created_at timestamptz`, `created_by uuid`, `updated_at`, `updated_by`, `deleted_at` (exclusão lógica quando fizer sentido), versão via `xmin`.
- Dinheiro `numeric(18,2)`; preço unitário `numeric(18,4)`; quantidade `numeric(18,3)`.
- Enums como `text` com *check constraint* (legível e fácil de migrar).
- JSONB só para dados realmente flexíveis (campos personalizados, configurações, *snapshots*).
- Busca textual: `pg_trgm` + `unaccent` (busca de produto por nome com erro de digitação e sem acento).
- Migrações EF por módulo (`dotnet ef migrations add X --context CatalogDbContext`), revisadas no PR. **Nunca** editar migração já aplicada em produção.
- Toda migração que cria tabela de negócio inclui a política de RLS (verificado por teste).

## 5. Frontend

Ver [50-frontend-ux.md §10](50-frontend-ux.md).

## 6. Git e fluxo de trabalho

- **Trunk-based**: `main` sempre implantável; *branches* curtas `feat/<modulo>-<resumo>`, `fix/...`, `chore/...`.
- **Conventional Commits**: `feat(catalog): add product variants`, `fix(pos): rounding on split payment`.
- PR pequeno (ideal < 400 linhas), com link para a spec e o checklist do DoD.
- Versão semântica dos *releases* + CHANGELOG gerado automaticamente.
- *Feature flags* por tenant para liberar funcionalidades aos poucos (clientes piloto primeiro).
