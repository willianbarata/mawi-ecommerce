import { describe, expect, it } from 'vitest';
import { buildTerminologyOverrides, getProfileBaseTerminology, isValidFieldKey, slugifyFieldKey } from './organizationConfig';

describe('organizationConfig', () => {
  it('slugifyFieldKey converte rótulo em português para snake_case válido', () => {
    expect(slugifyFieldKey('Espécie indicada')).toBe('especie_indicada');
    expect(slugifyFieldKey('Grau OD (Longe)')).toBe('grau_od_longe');
    expect(slugifyFieldKey('123 Código')).toBe('c_123_codigo');
    expect(isValidFieldKey(slugifyFieldKey('Espécie indicada'))).toBe(true);
  });

  it('valida chaves de campo personalizado segundo a regra do domínio', () => {
    expect(isValidFieldKey('grau_od')).toBe(true);
    expect(isValidFieldKey('A_maiuscula')).toBe(false);
    expect(isValidFieldKey('1numero')).toBe(false);
    expect(isValidFieldKey('a')).toBe(false);
  });

  it('resolve terminologia base do perfil e extrai apenas sobrescritas do tenant', () => {
    const healthBase = getProfileBaseTerminology('health');
    expect(healthBase.customer).toBe('Paciente');
    expect(healthBase.appointment).toBe('Consulta');

    const edited = { ...healthBase, customer: 'Beneficiário', customers: 'Beneficiários' };
    const overrides = buildTerminologyOverrides(edited, 'health');
    expect(overrides).toEqual({ customer: 'Beneficiário', customers: 'Beneficiários' });
  });
});
