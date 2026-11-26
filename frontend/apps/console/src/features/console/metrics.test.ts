import { describe, expect, it } from 'vitest';
import type { ConsoleTenantDto, PlanDto } from '@orbe/api-client';
import { computeConsoleMetrics, TENANT_STATUS_INFO } from './metrics';

const PLANS: PlanDto[] = [
  { code: 'essencial', name: 'Essencial', monthlyPrice: 99, maxCommercialModules: 1, maxUsers: 2, maxEstablishments: 1 },
  { code: 'profissional', name: 'Profissional', monthlyPrice: 199, maxCommercialModules: 3, maxUsers: 5, maxEstablishments: 1 },
  { code: 'completo', name: 'Completo', monthlyPrice: 399, maxCommercialModules: 6, maxUsers: 15, maxEstablishments: 2 },
];

const makeTenant = (overrides: Partial<ConsoleTenantDto>): ConsoleTenantDto => ({
  id: '0193a000-0000-7000-8000-000000000001',
  name: 'Pizzaria Napoli',
  slug: 'pizzaria-napoli',
  profileCode: 'food_service',
  planCode: 'profissional',
  status: 'Active',
  createdAt: '2026-11-01T10:00:00Z',
  trialEndsAt: null,
  modules: 2,
  ...overrides,
});

describe('computeConsoleMetrics', () => {
  it('calcula MRR somando tenants ativos e com pagamento pendente pelo preço do plano', () => {
    const tenants: ConsoleTenantDto[] = [
      makeTenant({ id: '1', status: 'Active', planCode: 'profissional' }),
      makeTenant({ id: '2', status: 'Active', planCode: 'completo' }),
      makeTenant({ id: '3', status: 'PastDue', planCode: 'essencial' }),
      makeTenant({ id: '4', status: 'Trial', planCode: 'profissional' }),
      makeTenant({ id: '5', status: 'Canceled', planCode: 'profissional' }),
    ];

    const metrics = computeConsoleMetrics(tenants, PLANS);

    expect(metrics.mrr).toBe(199 + 399 + 99);
    expect(metrics.activeCount).toBe(2);
    expect(metrics.pastDueCount).toBe(1);
    expect(metrics.trialCount).toBe(1);
    expect(metrics.canceledCount).toBe(1);
    expect(metrics.churnRatePercent).toBe(25);
    expect(metrics.totalCount).toBe(5);
  });

  it('retorna zeros quando não há tenants cadastrados', () => {
    const metrics = computeConsoleMetrics([], PLANS);
    expect(metrics.mrr).toBe(0);
    expect(metrics.activeCount).toBe(0);
    expect(metrics.trialCount).toBe(0);
    expect(metrics.churnRatePercent).toBe(0);
  });

  it('mapeia todos os status da régua de inadimplência (RN-PLT-02)', () => {
    expect(TENANT_STATUS_INFO.Trial?.tone).toBe('info');
    expect(TENANT_STATUS_INFO.Active?.tone).toBe('success');
    expect(TENANT_STATUS_INFO.PastDue?.tone).toBe('warning');
    expect(TENANT_STATUS_INFO.ReadOnly?.tone).toBe('danger');
    expect(TENANT_STATUS_INFO.Suspended?.tone).toBe('danger');
    expect(TENANT_STATUS_INFO.Canceled?.tone).toBe('neutral');
  });
});
