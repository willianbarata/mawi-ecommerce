/** Regras de tela da OS (F10): colunas do quadro, cores por etapa e situação do prazo. */

export const BOARD_COLUMNS = ['Open', 'Diagnosing', 'QuoteSent', 'Approved', 'InProgress', 'WaitingParts', 'Completed'] as const;

export const PRIORITIES = ['Low', 'Normal', 'High', 'Urgent'] as const;

export const FINAL_STATUSES = ['Delivered', 'Closed', 'Rejected', 'Canceled'];

export const STATUS_TONE: Record<string, 'neutral' | 'info' | 'warning' | 'success' | 'danger'> = {
  Open: 'neutral',
  Diagnosing: 'info',
  QuoteSent: 'warning',
  Approved: 'info',
  InProgress: 'info',
  WaitingParts: 'warning',
  Completed: 'success',
  Delivered: 'success',
  Closed: 'neutral',
  Rejected: 'danger',
  Canceled: 'danger',
};

const localDay = (d: Date) => new Date(d.getTime() - d.getTimezoneOffset() * 60000).toISOString().slice(0, 10);

/** Prazo colorido: atrasada, vence hoje ou futuro; OS já concluída/entregue/encerrada não tem prazo a cobrar. */
export function dueState(dueAt: string | null | undefined, status: string, now: Date): 'overdue' | 'today' | 'later' | 'none' {
  if (!dueAt || status === 'Completed' || FINAL_STATUSES.includes(status)) return 'none';
  const due = new Date(dueAt);
  if (due.getTime() < now.getTime()) return 'overdue';
  return localDay(due) === localDay(now) ? 'today' : 'later';
}

/** Endereço público da loja (link do orçamento/acompanhamento). */
export function publicLink(domain: string | null | undefined, path: string): string | null {
  if (!domain) return null;
  return domain.endsWith('.localhost') ? `http://${domain}:3001${path}` : `https://${domain}${path}`;
}

/** Total do orçamento proposto (opções do mesmo grupo contam pela mais cara, como teto). */
export function proposedTotal(items: { total: number; optionGroup: string | null; status: string }[]): number {
  const loose = items.filter((i) => !i.optionGroup).reduce((s, i) => s + i.total, 0);
  const groups = new Map<string, number>();
  for (const i of items.filter((x) => x.optionGroup)) groups.set(i.optionGroup!, Math.max(groups.get(i.optionGroup!) ?? 0, i.total));
  return Math.round((loose + [...groups.values()].reduce((s, v) => s + v, 0)) * 100) / 100;
}

export const FIELD_TYPES = ['YesNo', 'Text', 'Number', 'Photo', 'Signature', 'Damage'] as const;

/** Zonas da marcação de avarias (veículo e aparelho). */
export const DAMAGE_ZONES = ['front', 'rear', 'left', 'right', 'top', 'screen', 'back', 'other'] as const;

/** Chave estável do item do checklist a partir do rótulo ("Km atual" → "km_atual"), sem repetir as já usadas. */
export function fieldKey(label: string, used: Set<string>): string {
  const base =
    label
      .normalize('NFD')
      .replace(/[̀-ͯ]/g, '')
      .toLowerCase()
      .replace(/[^a-z0-9]+/g, '_')
      .replace(/^_+|_+$/g, '')
      .slice(0, 32) || 'item';
  let key = base;
  for (let i = 2; used.has(key); i++) key = `${base}_${i}`;
  return key;
}
