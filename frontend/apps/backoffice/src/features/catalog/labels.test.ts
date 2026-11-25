import { describe, expect, it } from 'vitest';
import { marginPercent } from './labels';

describe('marginPercent', () => {
  it('calcula a margem sobre o preço de venda', () => {
    expect(marginPercent(100, 60)).toBe(40);
    expect(marginPercent(49.9, 20)).toBe(59.9);
    expect(marginPercent(10, null)).toBeNull();
    expect(marginPercent(0, 5)).toBeNull();
  });
});
