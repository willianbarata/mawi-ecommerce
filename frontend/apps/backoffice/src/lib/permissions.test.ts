import { describe, expect, it } from 'vitest';
import { can } from './permissions';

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
