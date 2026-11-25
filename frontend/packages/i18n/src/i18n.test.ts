import { describe, expect, it } from 'vitest';
import { createTranslator, petShopOverrides, resolveTerminology } from './index';

describe('terminologia por perfil', () => {
  it('usa termos do perfil de saúde', () => {
    const t = createTranslator(resolveTerminology('health'));
    expect(t('nav.customers')).toBe('Pacientes');
    expect(t('nav.schedule')).toBe('Consultas');
  });

  it('sobrescritas do tenant têm prioridade sobre o perfil', () => {
    const t = createTranslator(resolveTerminology('retail', petShopOverrides));
    expect(t('nav.customers')).toBe('Tutores');
  });

  it('interpola parâmetros e devolve a chave quando não existe', () => {
    const t = createTranslator(resolveTerminology(undefined));
    expect(t('validation.min', { min: 1 })).toBe('O valor mínimo é 1.');
    expect(t('common.save')).toBe('Salvar');
  });
});
