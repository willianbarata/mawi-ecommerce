import { describe, expect, it } from 'vitest';
import { remaining } from './PixPaymentDialog';

describe('Pix', () => {
  it('mostra o tempo restante e nunca fica negativo', () => {
    const now = Date.parse('2026-11-26T21:00:00Z');
    expect(remaining('2026-11-26T21:30:00Z', now)).toBe('30:00');
    expect(remaining('2026-11-26T21:00:59Z', now)).toBe('00:59');
    expect(remaining('2026-11-26T20:59:00Z', now)).toBe('00:00');
  });
});
