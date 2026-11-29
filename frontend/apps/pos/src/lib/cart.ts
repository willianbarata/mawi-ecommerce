/**
 * Regras da tela de venda que rodam no aparelho (F7-FE-02/03). O total cobrado é sempre o do servidor
 * (prévia online ou recálculo na sincronização); o cálculo local só serve para o caixa sem internet.
 */

export interface CartLine {
  key: string;
  itemId: string;
  variantId: string | null;
  name: string;
  unit: string;
  price: number;
  quantity: number;
  fractional: boolean;
}

export interface PaymentEntry {
  method: PaymentMethod;
  amount: number;
  received?: number;
  reference?: string;
}

export type PaymentMethod = 'Cash' | 'Pix' | 'CreditCard' | 'DebitCard' | 'Voucher';

export const PAYMENT_METHODS: PaymentMethod[] = ['Cash', 'Pix', 'CreditCard', 'DebitCard', 'Voucher'];

export const round2 = (v: number): number => Math.round((v + Number.EPSILON) * 100) / 100;

/** "3*7891000100103" → 3 × código; "0,5*00123" aceita quantidade decimal (kg). */
export function parseScan(input: string): { quantity: number; code: string } {
  const text = input.trim();
  const match = /^(\d+(?:[.,]\d+)?)\s*[*xX]\s*(.+)$/.exec(text);
  if (!match) return { quantity: 1, code: text };
  const quantity = Number(match[1]!.replace(',', '.'));
  return { quantity: quantity > 0 ? quantity : 1, code: match[2]!.trim() };
}

/** Código de barras, SKU ou etiqueta de balança (só dígitos) vs. busca por nome. */
export const looksLikeCode = (text: string): boolean => /^[0-9A-Za-z-]{3,}$/.test(text) && /\d/.test(text);

export function addLine(lines: CartLine[], line: Omit<CartLine, 'key'>): CartLine[] {
  const key = `${line.itemId}:${line.variantId ?? ''}`;
  const existing = lines.find((l) => l.key === key);
  if (existing && !line.fractional) {
    return lines.map((l) => (l.key === key ? { ...l, quantity: round3(l.quantity + line.quantity) } : l));
  }
  // Itens pesados entram cada um na sua linha (cada etiqueta tem o seu peso).
  return [...lines, { ...line, key: existing ? `${key}:${lines.length}` : key }];
}

const round3 = (v: number) => Math.round(v * 1000) / 1000;

export function setQuantity(lines: CartLine[], key: string, quantity: number): CartLine[] {
  return quantity <= 0 ? lines.filter((l) => l.key !== key) : lines.map((l) => (l.key === key ? { ...l, quantity: round3(quantity) } : l));
}

export interface Discount {
  percent?: number;
  amount?: number;
  reason?: string;
}

/** Total sem internet (preço do cache × quantidade, desconto aplicado como no servidor). */
export function localTotals(lines: CartLine[], discount?: Discount): { subtotal: number; discount: number; total: number } {
  const subtotal = round2(lines.reduce((sum, l) => sum + round2(l.price * l.quantity), 0));
  const off = discount?.amount != null ? Math.min(discount.amount, subtotal) : discount?.percent != null ? round2((subtotal * discount.percent) / 100) : 0;
  return { subtotal, discount: off, total: round2(subtotal - off) };
}

export const paidAmount = (payments: PaymentEntry[]): number => round2(payments.reduce((s, p) => s + p.amount, 0));

export const remainingAmount = (total: number, payments: PaymentEntry[]): number => Math.max(0, round2(total - paidAmount(payments)));

export const changeAmount = (payments: PaymentEntry[]): number =>
  round2(payments.filter((p) => p.method === 'Cash').reduce((s, p) => s + Math.max(0, (p.received ?? p.amount) - p.amount), 0));

/**
 * Lança um pagamento contra o que falta. Dinheiro aceita valor maior (vira troco, RN-POS-02);
 * as outras formas ficam limitadas ao que falta.
 */
export function addPayment(total: number, payments: PaymentEntry[], method: PaymentMethod, typed: number, reference?: string): PaymentEntry[] {
  const remaining = remainingAmount(total, payments);
  if (remaining <= 0 || !(typed > 0)) return payments;
  if (method === 'Cash') return [...payments, { method, amount: Math.min(typed, remaining), received: round2(typed) }];
  return [...payments, { method, amount: round2(Math.min(typed, remaining)), reference }];
}

/** Notas sugeridas para o troco (próximas cédulas acima do que falta). */
export function cashShortcuts(remaining: number): number[] {
  const notes = [2, 5, 10, 20, 50, 100, 200];
  const ups = notes.filter((n) => n > remaining).slice(0, 3);
  const round = Math.ceil(remaining / 10) * 10;
  return [...new Set([remaining, ...(round > remaining ? [round] : []), ...ups])].slice(0, 4).map(round2);
}

/** Cédulas e moedas para a contagem do fechamento (F7-FE-06). */
export const DENOMINATIONS = [200, 100, 50, 20, 10, 5, 2, 1, 0.5, 0.25, 0.1, 0.05];

export const countedTotal = (count: Record<string, number>): number =>
  round2(DENOMINATIONS.reduce((s, d) => s + d * (count[String(d)] ?? 0), 0));
