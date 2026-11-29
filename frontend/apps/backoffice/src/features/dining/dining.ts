/** Regras de tela do salão e da cozinha (F8-FE), sem dependência de React — testadas em dining.test.ts. */

export type TableStatus = 'Free' | 'Occupied' | 'BillRequested';

export const minutesSince = (iso: string | null | undefined, now: Date): number =>
  iso ? Math.max(0, Math.floor((now.getTime() - new Date(iso).getTime()) / 60000)) : 0;

/** Cor do card do KDS pelo tempo de espera (verde → amarelo → vermelho, docs/31 §6). */
export function ticketTone(createdAt: string, now: Date, warnMinutes: number, lateMinutes: number): 'ok' | 'warn' | 'late' {
  const m = minutesSince(createdAt, now);
  return m >= lateMinutes ? 'late' : m >= warnMinutes ? 'warn' : 'ok';
}

/** Próximo passo do ticket no KDS (na expedição, pronto → entregue). */
export function nextTicketStatus(status: string): 'Preparing' | 'Ready' | 'Done' | null {
  if (status === 'New') return 'Preparing';
  if (status === 'Preparing') return 'Ready';
  if (status === 'Ready') return 'Done';
  return null;
}

/** Tickets que chegaram desde a última leitura (som de novo pedido). */
export function arrivals(previous: Set<string>, ids: string[]): string[] {
  return ids.filter((id) => !previous.has(id));
}

/** Endereço do QR da mesa (página pública da mesa na loja). */
export function tableUrl(domain: string, token: string): string {
  const host = domain.trim().toLowerCase();
  return host.endsWith('.localhost') ? `http://${host}:3001/mesa/${token}` : `https://${host}/mesa/${token}`;
}

/** Item lançado no aparelho e ainda não confirmado pelo servidor (CA-FOOD-05: mesmo clientId = sem duplicar). */
export interface PendingTabItem {
  clientId: string;
  itemId: string;
  variantId: string | null;
  quantity: number;
  notes: string | null;
  modifiers: { groupId: string; optionId: string; quantity: number }[];
  name: string;
  description: string | null;
  unitEstimate: number;
}

const key = (tabId: string) => `orbe.dining.pending.${tabId}`;

export function loadPending(storage: Pick<Storage, 'getItem'>, tabId: string): PendingTabItem[] {
  try {
    return JSON.parse(storage.getItem(key(tabId)) ?? '[]') as PendingTabItem[];
  } catch {
    return [];
  }
}

export function savePending(storage: Pick<Storage, 'setItem' | 'removeItem'>, tabId: string, items: PendingTabItem[]): void {
  if (items.length === 0) storage.removeItem(key(tabId));
  else storage.setItem(key(tabId), JSON.stringify(items));
}

/** Erro de rede (sem internet): os itens continuam no aparelho para reenviar. */
export const isOffline = (e: unknown): boolean => e instanceof TypeError || (typeof navigator !== 'undefined' && !navigator.onLine);
