# ADR-002 — Provedor fiscal

Status: Proposta (aguarda a lista de municípios dos pilotos e a cotação — F0-PR-03)
Data: 2026-12-14

## Contexto
O módulo `fiscal` está pronto para homologação com o **provedor simulado**: `IFiscalProvider` em `Fiscal.Application/FiscalUseCases.cs` (`SendAsync`, `CancelAsync`, `CorrectAsync`, `DisableAsync`). Sem provedor real ficam travados:

- F6-BE-01 (adaptador real) e F6-QA-02 (testes noturnos contra a homologação);
- a emissão em produção, que é o critério de saída da F6 e condição do M2 (restaurante com NFC-e);
- a contingência de NFC-e integrada ao PDV offline (F6-BE-09, F7).

A spec (docs/20 §fiscal) define os critérios: **cobertura de NFS-e nos municípios-alvo, preço por nota, contingência de NFC-e e suporte à reforma tributária** (RN-FIS-06, CBS/IBS/IS com vigência).

Fatos que pesam na escolha:
- **NFS-e Padrão Nacional.** Com a adesão crescente dos municípios ao emissor nacional (e a obrigatoriedade anunciada para o Simples Nacional em 2026, ainda a confirmar em fonte oficial), a cobertura municipal deixa de ser o único diferencial. Ainda assim, municípios fora do padrão nacional continuam com webservice próprio, e é aí que os provedores se diferenciam.
- **Multi-tenant.** Cada tenant é um CNPJ (às vezes vários, um por unidade). O preço precisa escalar por **nota**, não por CNPJ cadastrado: muitos tenants pequenos emitem poucas notas.
- **NFC-e offline de verdade.** Quando a loja está **sem internet**, nenhum provedor em nuvem recebe a venda. A contingência offline (tpEmis 9) exige gerar e assinar o XML **localmente**, com o certificado A1, e transmitir depois. Isso é responsabilidade do PDV ou do agente, não do provedor. Do provedor esperamos: aceitar o XML já assinado em contingência, e tratar a contingência quando a **SEFAZ** estiver fora.
- **Certificado A1.** Guardar o certificado no provedor simplifica tudo, mas a NFC-e offline precisa dele também no agente local.

## Opções consideradas
Preços públicos consultados em 14/12/2026. A página da Focus mostra faixas diferentes conforme a versão; os outros dois não publicam tabela comparável. **Cotar os três.**

| Opção | Prós | Contras | Custo (referência) |
|---|---|---|---|
| **Focus NFe** | Uma API para NF-e, NFC-e, NFS-e (municipal e **Nacional**), CT-e, MDF-e, e recebimento de notas de entrada (útil no estoque). Planos com **CNPJs ilimitados**, que servem ao modelo SaaS. Lista pública de cidades homologadas, documentação aberta, ambiente de homologação gratuito | Preço em pacote mensal: se o volume ficar abaixo do pacote, paga ociosidade. Suporte a XML assinado localmente (contingência offline) a confirmar | Faixa pública de R$ 548/mês com 4.000 notas e R$ 0,12 por nota adicional, com CNPJs ilimitados (outras faixas: 100 notas com excedente de R$ 0,10) |
| **Nuvem Fiscal** | API moderna (REST e OpenAPI), cobrança por uso, NF-e, NFC-e e NFS-e, consulta de CNPJ e CEP na mesma conta. Bom encaixe com o cliente gerado a partir do OpenAPI | Empresa mais nova: confirmar a cobertura de NFS-e municipal fora do padrão nacional e o SLA | Não publicado de forma comparável: cotar |
| **PlugNotas (TecnoSpeed)** | Empresa antiga no mercado fiscal, grande base de municípios, suporte técnico forte para software houses, NF-e, NFC-e, NFS-e e MDF-e | Modelo comercial voltado a revenda (contrato e mínimo mensal). Documentação menos aberta | Não publicado: cotar |

O eNotas está citado na spec, mas é focado em NFS-e e infoprodutos; fica fora desta primeira escolha. Emissão direta na SEFAZ fica para depois do M5: é proibida nesta fase (F6-BE-01).

## Decisão (proposta)
**Focus NFe como provedor do MVP**, com a **Nuvem Fiscal como alternativa cotada em paralelo**.

Por que a Focus: é a única com preço público que **não cobra por CNPJ**, o que encaixa no modelo de muitos tenants pequenos. Cobre todos os documentos que a plataforma já gera (NFC-e no PDV e no salão, NF-e e NFS-e na OS — RN-FIS-03) e o padrão nacional da NFS-e. Também recebe as notas de entrada, que abrem caminho para a entrada de estoque por XML.

A decisão final depende da **lista de municípios dos pilotos** (F0-PR-06). Regra de desempate: se algum município de piloto não estiver homologado na Focus e estiver na Nuvem Fiscal ou na PlugNotas, este ADR é revisto antes de ser aceito.

### Antes de mudar o status para "Aceita"
- [ ] Municípios dos pilotos conferidos na lista de cidades homologadas (NFS-e municipal ou Nacional).
- [ ] Cotação dos três para o volume estimado (pilotos: ~5 CNPJs, ~3.000 notas/mês; M5: 500 tenants).
- [ ] Confirmar: envio de **XML de NFC-e já assinado em contingência offline** (gerado pelo agente/PDV) e o retorno da autorização posterior.
- [ ] Confirmar: campos de **CBS/IBS** (ano-teste 2026) aceitos na API e o calendário de atualização dos leiautes.
- [ ] Confirmar: webhook de retorno (autenticação, reenvio) e o identificador do CNPJ/empresa no payload, para resolver o tenant.
- [ ] Confirmar: upload do certificado A1 por API e o aviso de vencimento (a rotina F6 de verificação já existe).

## Consequências
- O adaptador `FocusNfeFiscalProvider` implementa `IFiscalProvider`. O simulado continua como padrão em desenvolvimento e na CI; a homologação real roda nos testes noturnos (F6-QA-02), com o token em segredo do pipeline.
- **A NFC-e offline vira trabalho nosso** (F7): o agente ou o PDV gera e assina o XML com o A1 local e o envia quando a rede volta. Isso exige guardar o certificado também no dispositivo, criptografado, e entra na revisão de segurança (F5-OP-02).
- XMLs e DANFEs passam a vir do provedor. O armazenamento por 5 anos em arquivos (pendência de F6-BE-08) fica independente do provedor, para a troca não perder histórico.
- O custo por nota entra nos limites por plano (F12-BE-07). Planos com emissão ilimitada precisam de teto de uso.
- Revisar no fim do M2 (restaurante emitindo em produção) e sempre que um novo município de cliente não for coberto.

## Fontes (consultadas em 14/12/2026)
- Focus NFe — preços: https://focusnfe.com.br/precos/ · comparativo do próprio fornecedor: https://focusnfe.com.br/compare/
- TecnoSpeed — recursos do PlugNotas: https://blog.tecnospeed.com.br/plugnotas/
- Comparativos de terceiros (escritos por concorrente; usar com cautela): https://www.notaas.com.br/blog/post/api-emissao-nota-fiscal-comparativo-plataformas-2026/
- Receita Federal — NFS-e na reforma tributária (material de apoio): https://www.gov.br/receitafederal/pt-br/acesso-a-informacao/acoes-e-programas/programas-e-atividades/reforma-tributaria-do-consumo/curso/material-de-apoio/5deg-modulo-cfc-rfb-obrigacoes-acessorias-documentos-fiscais-nfs-e-hermano.pdf
