/** Formatação brasileira (docs/50 §4, item 8). Dinheiro trafega como string decimal da API: "129.90". */

const brl = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });
const decimal3 = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 3 });
const percent = new Intl.NumberFormat('pt-BR', { style: 'percent', maximumFractionDigits: 2 });

export const DEFAULT_TIME_ZONE = 'America/Sao_Paulo';

/** "1234.5" | 1234.5 → "R$ 1.234,50" (espaço não separável normalizado para espaço comum). */
export function formatMoney(value: number | string | null | undefined): string {
  const n = typeof value === 'string' ? Number(value) : value ?? 0;
  return brl.format(Number.isFinite(n) ? n : 0).replace(/\u00a0/g, ' ');
}

/** Converte centavos digitados (máscara da direita para a esquerda) em valor: 12345 → 123.45 */
export const centsToAmount = (cents: number): number => Math.round(cents) / 100;

/** Converte texto digitado ("R$ 1.234,56") em número 1234.56. */
export function parseMoney(text: string): number {
  const digits = text.replace(/\D/g, '');
  return digits ? Number(digits) / 100 : 0;
}

export const formatQuantity = (value: number, unit?: string): string =>
  `${decimal3.format(value)}${unit ? ` ${unit}` : ''}`;

/** 10 → "10%"; aceita valor em pontos percentuais (0–100). */
export const formatPercent = (points: number): string => percent.format(points / 100);

export function formatDate(value: string | Date, timeZone = DEFAULT_TIME_ZONE): string {
  return new Intl.DateTimeFormat('pt-BR', { dateStyle: 'short', timeZone }).format(new Date(value));
}

export function formatTime(value: string | Date, timeZone = DEFAULT_TIME_ZONE): string {
  return new Intl.DateTimeFormat('pt-BR', { hour: '2-digit', minute: '2-digit', timeZone }).format(new Date(value));
}

export function formatDateTime(value: string | Date, timeZone = DEFAULT_TIME_ZONE): string {
  return `${formatDate(value, timeZone)} ${formatTime(value, timeZone)}`;
}

/** "há 5 min", "há 2 h", "ontem" — usado em pedidos, KDS e timelines. */
export function formatRelative(value: string | Date, now: Date = new Date()): string {
  const diffSec = Math.round((now.getTime() - new Date(value).getTime()) / 1000);
  if (diffSec < 60) return 'agora';
  const min = Math.floor(diffSec / 60);
  if (min < 60) return `há ${min} min`;
  const h = Math.floor(min / 60);
  if (h < 24) return `há ${h} h`;
  const d = Math.floor(h / 24);
  return d === 1 ? 'ontem' : `há ${d} dias`;
}
