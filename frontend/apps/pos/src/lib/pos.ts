'use client';

import {
  ApiError,
  configureApiClient,
  createPosSale,
  okData,
  posLookup,
  stepUp,
  syncPosCatalog,
  type PosCatalogItem,
  type PosSaleCommand,
  type PosSaleResultDto,
} from '@orbe/api-client';
import type { CachedItem, PosDatabase } from '@/offline/db';
import type { SendSale } from '@/offline/syncQueue';

// Toda chamada vai pelo BFF do próprio app: tokens e chave do aparelho ficam em cookies HttpOnly.
configureApiClient({ baseUrl: '/api/bff' });

const TERMINAL_KEY = 'orbe.pos.terminal';

export const storedTerminal = (): string | null => (typeof window === 'undefined' ? null : window.localStorage.getItem(TERMINAL_KEY));
export const storeTerminal = (id: string | null) => (id ? window.localStorage.setItem(TERMINAL_KEY, id) : window.localStorage.removeItem(TERMINAL_KEY));

/** Erro de rede (sem internet / API fora): a venda vai para a fila do aparelho. */
export const isNetworkError = (e: unknown): boolean => e instanceof TypeError || (e instanceof ApiError && e.status >= 502 && e.status <= 504);

export const errorCode = (e: unknown): string | undefined => (e instanceof ApiError ? e.code : undefined);

export const errorMessage = (e: unknown, fallback: string): string =>
  e instanceof ApiError ? (e.problem.detail ?? e.problem.title ?? fallback) : fallback;

/** Item do cache local com os campos que a venda precisa. */
export type LocalItem = CachedItem & { fractional?: boolean; variants?: PosCatalogItem['variants'] };

/** F7-FE-07: baixa o catálogo do canal PDV para o IndexedDB (cache para vender sem internet). */
export async function syncCatalog(db: PosDatabase): Promise<number> {
  const items = okData(await syncPosCatalog()) ?? [];
  const now = new Date().toISOString();
  await db.transaction('rw', db.items, async () => {
    await db.items.clear();
    await db.items.bulkPut(
      items.map((i) => ({ id: i.id, name: i.name, sku: i.sku ?? undefined, barcodes: [...i.barcodes, ...i.variants.flatMap((v) => (v.barcode ? [v.barcode] : []))], price: i.price, unit: i.unit, fractional: i.fractional, variants: i.variants, updatedAt: now }) as LocalItem),
    );
  });
  await db.syncState.put({ key: 'catalogAt', value: now });
  return items.length;
}

export interface FoundItem {
  item: LocalItem;
  variantId: string | null;
  quantity: number;
  price: number;
}

/** Procura pelo código: online usa o servidor (etiqueta de balança, variações); offline usa o cache. */
export async function findByCode(db: PosDatabase, terminalId: string, code: string): Promise<FoundItem | null> {
  try {
    const found = okData(await posLookup(terminalId, { code }));
    if (!found) return null;
    const item = found.item;
    const variant = item.variants.find((v) => v.id === found.variantId);
    const quantity = found.quantity;
    const price = found.labelPrice != null && quantity > 0 ? found.labelPrice / quantity : (variant?.price ?? item.price);
    return { item: { id: item.id, name: variant ? `${item.name} ${variant.label}` : item.name, sku: item.sku ?? undefined, barcodes: item.barcodes, price: item.price, unit: item.unit, fractional: item.fractional, variants: item.variants, updatedAt: '' }, variantId: found.variantId ?? null, quantity, price };
  } catch (e) {
    if (e instanceof ApiError && e.status === 404) return null;
    if (!isNetworkError(e)) throw e;
  }

  const local = ((await db.items.where('barcodes').equals(code).first()) ?? (await db.items.where('sku').equals(code).first())) as LocalItem | undefined;
  if (!local) return null;
  const variant = local.variants?.find((v) => v.barcode === code || v.sku === code);
  return { item: variant ? { ...local, name: `${local.name} ${variant.label}` } : local, variantId: variant?.id ?? null, quantity: 1, price: variant?.price ?? local.price };
}

export async function searchByName(db: PosDatabase, text: string): Promise<LocalItem[]> {
  const q = text.trim().toLocaleLowerCase('pt-BR');
  if (q.length < 2) return [];
  return (await db.items.filter((i) => i.name.toLocaleLowerCase('pt-BR').includes(q)).limit(12).toArray()) as LocalItem[];
}

/** PIN do supervisor → token de autorização de uso único (CA-POS-06). */
export async function authorizeSupervisor(pin: string): Promise<string | null> {
  try {
    return okData(await stepUp({ pin, permission: 'pos.cash.supervise' }))?.authorizationToken ?? null;
  } catch {
    return null;
  }
}

/** Envio de uma venda da fila offline (mesmo clientId → idempotente no servidor). */
export const sendQueuedSale: SendSale = async (sale) => {
  try {
    await createPosSale({ ...(sale.payload as PosSaleCommand), offline: true });
    return 'ok';
  } catch (e) {
    return isNetworkError(e) ? 'retry' : e instanceof ApiError && e.status >= 500 ? 'retry' : 'rejected';
  }
};

export type SaleOutcome = { kind: 'done'; result: PosSaleResultDto } | { kind: 'offline' };

export { paymentMethodLabel, sortVariants } from './variants';
