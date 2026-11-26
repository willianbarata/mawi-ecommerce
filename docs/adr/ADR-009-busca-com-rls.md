# ADR-009 — Busca textual sob Row-Level Security

Status: Aceita (com revisão prevista)
Data: 2026-11-26

## Contexto
O teste F2-QA-02 (100 mil itens, p95 < 200 ms) mostrou que a busca do catálogo **não usa o índice trigram** (`ix_items_search_text_trgm`) quando executada pelo papel da aplicação (`orbe_app`, sujeito a RLS).

`EXPLAIN ANALYZE` com 100 mil itens num tenant:

| Consulta | Sem RLS (admin) | Com RLS (`orbe_app`) |
|---|---|---|
| `search_text LIKE '%termo%'` | **2 ms** (Bitmap Index Scan no trigram) | 42 ms (varredura) |
| `LIKE … OR EXISTS (aplicação veicular)` | 176 ms (varredura + subconsulta por linha) | 189 ms |

Causas:
1. **`OR EXISTS` na aplicação veicular**: impede qualquer índice, mesmo sem RLS. É problema nosso e foi corrigido.
2. **Operador `LIKE` (`textlike`) não é `LEAKPROOF`**: com RLS, o PostgreSQL não usa um operador "não à prova de vazamento" como condição de índice antes da política de segurança, e cai na varredura do tenant.

## Decisão (agora)
- Marca e modelo do veículo entram no `search_text`, e a busca livre é uma única condição `LIKE` por palavra (mais o `@>` nos códigos OEM). O filtro explícito por veículo (marca/modelo/ano) continua como subconsulta.
- Índice `(tenant_id, name)` para a listagem ordenada.
- A página é buscada antes da contagem: quando a primeira página vem incompleta, o total é o tamanho dela, sem segunda varredura.
- Resultado: p95 de **182 ms** com 100 mil itens (antes, 248 ms). A listagem sem filtro foi de 245 ms para 45 ms, e as buscas seletivas caíram pela metade.

## Opções para quando um tenant passar de ~100 mil itens (revisar na F12-BE-07)
- **`ALTER FUNCTION pg_catalog.textlike(text, text) LEAKPROOF`**, executado por superusuário. O `LIKE` só pode falhar pelo padrão informado, nunca pelo conteúdo da linha, por isso o risco é baixo. Exige superusuário: possível no PostgreSQL próprio, depende do provedor no gerenciado (ADR-003).
- **Função `SECURITY DEFINER`** de propriedade de um papel com `BYPASSRLS` que filtra explicitamente `tenant_id = current_setting('app.tenant_id')` e devolve os ids, para usar o índice trigram com segurança.
- **Motor de busca dedicado** (Meilisearch/Typesense, ambos com licença permissiva) alimentado pelos eventos `CatalogItemCreated/Updated` (F2-BE-21), se a busca da vitrine exigir tolerância a erro de digitação.

## Consequências
- O teste `CatalogSearchPerformanceTests` (`Category=Performance`) passa a ser o guarda dessa meta. Ele roda junto com a suíte de integração.
- O `search_text` precisa ser recalculado sempre que um dado pesquisável mudar (já acontece no `SaveChangesAsync` do `CatalogDbContext`).
