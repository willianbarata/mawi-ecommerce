import { describe, expect, it } from 'vitest';
import { buildActivationChecklist, getProfileDashboardPreset } from './profileDashboard';

describe('profileDashboard', () => {
  it('retorna os cards e atalhos específicos de cada perfil de negócio', () => {
    const food = getProfileDashboardPreset('food_service');
    expect(food.metrics).toContain('open_orders');
    expect(food.metrics).toContain('sales_today');

    const beauty = getProfileDashboardPreset('beauty_wellness');
    expect(beauty.metrics[0]).toBe('schedule_today');

    const repair = getProfileDashboardPreset('repair_shop');
    expect(repair.metrics[0]).toBe('open_service_orders');

    const fallback = getProfileDashboardPreset('desconhecido');
    expect(fallback.profileCode).toBe('retail');
  });

  it('marca passos do checklist de ativação como concluídos conforme os dados da conta', () => {
    const emptySteps = buildActivationChecklist({
      establishments: [],
      settings: undefined,
      catalogTotalCount: 0,
      customersTotalCount: 0,
      members: [],
    });
    expect(emptySteps.every((s) => !s.completed)).toBe(true);

    const completedSteps = buildActivationChecklist({
      establishments: [
        {
          id: '1',
          name: 'Matriz',
          document: '11222333000181',
          stateRegistration: null,
          municipalRegistration: null,
          taxRegime: 'SimplesNacional',
          address: null,
          phone: '5511999999999',
          email: null,
          timeZone: 'America/Sao_Paulo',
          isHeadquarters: true,
          isActive: true,
          isPaused: false,
          isOpenNow: true,
          openingHours: [],
          exceptions: [],
        },
      ],
      settings: {
        logoUrl: 'https://cdn.teste/logo.webp',
        primaryColor: '#1e40af',
        secondaryColor: '#00897b',
        fontFamily: 'Inter',
        radius: 8,
        terminology: {},
      },
      catalogTotalCount: 5,
      customersTotalCount: 2,
      members: [
        { id: '1', userId: 'u1', name: 'Dono', email: 'a@b.com', phone: null, isOwner: true, status: 'Active', roleIds: [], establishmentIds: [], hasPin: true, lastLoginAt: null },
        { id: '2', userId: 'u2', name: 'Caixa', email: 'c@b.com', phone: null, isOwner: false, status: 'Active', roleIds: [], establishmentIds: [], hasPin: false, lastLoginAt: null },
      ],
    });

    expect(completedSteps.every((s) => s.completed)).toBe(true);
  });
});
