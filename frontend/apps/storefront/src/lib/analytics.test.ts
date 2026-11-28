import { describe, expect, it, vi } from 'vitest';
import { toPixelEvents, track } from './analytics';

function fakeWindow(consent: string | null) {
  const store = new Map<string, string>(consent ? [['orbe.consent', consent]] : []);
  return {
    localStorage: { getItem: (k: string) => store.get(k) ?? null } as Storage,
    gtag: vi.fn(),
    fbq: vi.fn(),
  };
}

const item = { id: 'p1', name: 'Pizza', price: 61, quantity: 2 };

describe('eventos de e-commerce (F4-FE-07)', () => {
  it('LGPD: nada é enviado sem "Aceitar todos"', () => {
    for (const consent of [null, 'essential']) {
      const w = fakeWindow(consent);
      track({ type: 'add_to_cart', item }, w);
      expect(w.gtag).not.toHaveBeenCalled();
      expect(w.fbq).not.toHaveBeenCalled();
    }
  });

  it('com consentimento envia para GA4 e Meta no formato de cada um', () => {
    const w = fakeWindow('all');
    track({ type: 'add_to_cart', item }, w);
    expect(w.gtag).toHaveBeenCalledWith('event', 'add_to_cart', { currency: 'BRL', value: 122, items: [{ item_id: 'p1', item_name: 'Pizza', price: 61, quantity: 2 }] });
    expect(w.fbq).toHaveBeenCalledWith('track', 'AddToCart', expect.objectContaining({ currency: 'BRL', value: 122, content_ids: ['p1'] }));
  });

  it('compra leva o número do pedido e o valor, sem dados do comprador', () => {
    const { ga, meta } = toPixelEvents({ type: 'purchase', transactionId: '1042', value: 186 });
    expect(ga).toEqual(['purchase', { currency: 'BRL', value: 186, transaction_id: '1042' }]);
    expect(meta).toEqual(['Purchase', { currency: 'BRL', value: 186 }]);
  });
});
