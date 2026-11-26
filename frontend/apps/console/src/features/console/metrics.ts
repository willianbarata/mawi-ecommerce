import type { ConsoleTenantDto, PlanDto } from '@orbe/api-client';
import type { StatusTone } from '@orbe/ui';

export interface ConsoleMetrics {
  mrr: number;
  activeCount: number;
  trialCount: number;
  pastDueCount: number;
  readOnlyCount: number;
  suspendedCount: number;
  canceledCount: number;
  churnRatePercent: number;
  totalCount: number;
}

export const TENANT_STATUS_INFO: Record<string, { label: string; tone: StatusTone; description: string }> = {
  Trial: {
    label: 'Em trial',
    tone: 'info',
    description: 'Período de avaliação gratuita (14 dias). Acesso completo aos módulos do plano.',
  },
  Active: {
    label: 'Ativo',
    tone: 'success',
    description: 'Assinatura ativa e pagamento em dia.',
  },
  PastDue: {
    label: 'Pagamento pendente',
    tone: 'warning',
    description: 'Fatura vencida (dia +1 a +9). Operação liberada com aviso no painel.',
  },
  ReadOnly: {
    label: 'Somente leitura',
    tone: 'danger',
    description: 'Inadimplente há 10+ dias (RN-PLT-02). Consultas liberadas; novas vendas e cadastros bloqueados.',
  },
  Suspended: {
    label: 'Suspenso',
    tone: 'danger',
    description: 'Inadimplente há 30+ dias. Acesso suspenso até regularização.',
  },
  Canceled: {
    label: 'Cancelado',
    tone: 'neutral',
    description: 'Assinatura encerrada. Dados preservados por 90 dias para exportação.',
  },
};

export const MODULE_NAMES: Record<string, string> = {
  pos: 'PDV',
  ecommerce: 'Loja virtual',
  foodservice: 'Cardápio e restaurante',
  menu: 'Cardápio digital',
  scheduling: 'Agendamento',
  serviceorders: 'Ordem de serviço',
  crm: 'CRM',
  catalog: 'Catálogo',
  inventory: 'Estoque',
  customers: 'Clientes',
  sales: 'Vendas',
  payments: 'Pagamentos',
  fiscal: 'Fiscal',
  finance: 'Financeiro',
};

/**
 * Calcula indicadores do Console (MRR, ativos, em trial, inadimplentes e churn)
 * cruzando a lista de tenants com os preços mensais do catálogo de planos.
 */
export function computeConsoleMetrics(tenants: ConsoleTenantDto[], plans: PlanDto[], totalCount?: number): ConsoleMetrics {
  const priceByPlan = new Map<string, number>(plans.map((p) => [p.code, p.monthlyPrice]));

  let mrr = 0;
  let activeCount = 0;
  let trialCount = 0;
  let pastDueCount = 0;
  let readOnlyCount = 0;
  let suspendedCount = 0;
  let canceledCount = 0;

  for (const tenant of tenants) {
    const planPrice = priceByPlan.get(tenant.planCode) ?? 0;
    switch (tenant.status) {
      case 'Active':
        activeCount += 1;
        mrr += planPrice;
        break;
      case 'Trial':
        trialCount += 1;
        break;
      case 'PastDue':
        pastDueCount += 1;
        mrr += planPrice;
        break;
      case 'ReadOnly':
        readOnlyCount += 1;
        break;
      case 'Suspended':
        suspendedCount += 1;
        break;
      case 'Canceled':
        canceledCount += 1;
        break;
      default:
        break;
    }
  }

  const baseForChurn = activeCount + pastDueCount + readOnlyCount + suspendedCount + canceledCount;
  const churnRatePercent = baseForChurn > 0 ? Number(((canceledCount / baseForChurn) * 100).toFixed(1)) : 0;

  return {
    mrr,
    activeCount,
    trialCount,
    pastDueCount,
    readOnlyCount,
    suspendedCount,
    canceledCount,
    churnRatePercent,
    totalCount: totalCount ?? tenants.length,
  };
}
