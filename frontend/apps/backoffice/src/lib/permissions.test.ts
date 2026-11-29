import { describe, expect, it } from 'vitest';
import { can, withActiveModules } from './permissions';

describe('can', () => {
  it('aplica curingas como o backend', () => {
    expect(can(['*'], 'identity.users.read')).toBe(true);
    expect(can(['identity.*'], 'identity.users.read')).toBe(true);
    expect(can(['identity.users.*'], 'identity.users.read')).toBe(true);
    expect(can(['identity.users.read'], 'identity.users.write')).toBe(false);
    expect(can(['identityx.*'], 'identity.users.read')).toBe(false);
    expect(can(undefined, 'x.y.z')).toBe(false);
  });
});

describe('menu por módulo ativo', () => {
  it('barbearia (sem cardápio) não vê salão nem cozinha; vê a agenda', () => {
    const items = [{ key: 'inicio' }, { key: 'salao' }, { key: 'cozinha' }, { key: 'agenda' }, { key: 'vendas' }];
    expect(withActiveModules(items, ['sales', 'scheduling']).map((i) => i.key)).toEqual(['inicio', 'agenda', 'vendas']);
    expect(withActiveModules(items, undefined)).toHaveLength(5);
  });
});
