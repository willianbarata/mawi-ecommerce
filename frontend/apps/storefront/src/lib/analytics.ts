/**
 * Eventos de e-commerce para GA4 e Meta Pixel (F4-FE-07). Só disparam com consentimento "Aceitar todos"
 * (LGPD) e quando o pixel da loja já carregou; sem dados pessoais do comprador, só produto e valores.
 */
export interface TrackItem {
  id: string;
  name: string;
  price: number;
  quantity: number;
}

export type StoreEvent =
  | { type: 'view_item'; item: TrackItem }
  | { type: 'add_to_cart'; item: TrackItem }
  | { type: 'begin_checkout'; value: number; items: TrackItem[] }
  | { type: 'purchase'; transactionId: string; value: number };

type Gtag = (command: 'event', name: string, params: Record<string, unknown>) => void;
type Fbq = (command: 'track', name: string, params: Record<string, unknown>) => void;

interface PixelWindow {
  localStorage: Storage;
  gtag?: Gtag;
  fbq?: Fbq;
}

const META_NAMES: Record<StoreEvent['type'], string> = {
  view_item: 'ViewContent',
  add_to_cart: 'AddToCart',
  begin_checkout: 'InitiateCheckout',
  purchase: 'Purchase',
};

const gaItem = (i: TrackItem) => ({ item_id: i.id, item_name: i.name, price: i.price, quantity: i.quantity });

/** Converte o evento da loja nos formatos do GA4 e do Meta. Exportado para os testes. */
export function toPixelEvents(e: StoreEvent): { ga: [string, Record<string, unknown>]; meta: [string, Record<string, unknown>] } {
  const currency = 'BRL';
  switch (e.type) {
    case 'view_item':
    case 'add_to_cart': {
      const value = e.item.price * e.item.quantity;
      return {
        ga: [e.type, { currency, value, items: [gaItem(e.item)] }],
        meta: [META_NAMES[e.type], { currency, value, content_ids: [e.item.id], content_type: 'product', content_name: e.item.name }],
      };
    }
    case 'begin_checkout':
      return {
        ga: [e.type, { currency, value: e.value, items: e.items.map(gaItem) }],
        meta: [META_NAMES[e.type], { currency, value: e.value, content_ids: e.items.map((i) => i.id), num_items: e.items.reduce((s, i) => s + i.quantity, 0) }],
      };
    case 'purchase':
      return {
        ga: [e.type, { currency, value: e.value, transaction_id: e.transactionId }],
        meta: [META_NAMES[e.type], { currency, value: e.value }],
      };
  }
}

export function track(e: StoreEvent, w: PixelWindow | undefined = typeof window === 'undefined' ? undefined : (window as unknown as PixelWindow)): void {
  if (!w || w.localStorage.getItem('mawi.consent') !== 'all') return;
  const { ga, meta } = toPixelEvents(e);
  try {
    w.gtag?.('event', ga[0], ga[1]);
    w.fbq?.('track', meta[0], meta[1]);
  } catch {
    // Pixel de terceiro com erro não pode quebrar a compra.
  }
}

/** Compra conta uma vez só por pedido, mesmo recarregando a página de obrigado. */
export function trackPurchaseOnce(sessionId: string, transactionId: string, value: number): void {
  if (typeof window === 'undefined') return;
  const key = `mawi.tracked.${sessionId}`;
  if (window.localStorage.getItem(key)) return;
  window.localStorage.setItem(key, '1');
  track({ type: 'purchase', transactionId, value });
}
