import type { StatusTone } from '@mawi/ui';

export const ORDER_STATUS: Record<string, { label: string; tone: StatusTone }> = {
  Draft: { label: 'Rascunho', tone: 'neutral' },
  Placed: { label: 'Recebido', tone: 'info' },
  Confirmed: { label: 'Confirmado', tone: 'info' },
  InPreparation: { label: 'Em preparo', tone: 'progress' },
  Ready: { label: 'Pronto', tone: 'warning' },
  Dispatched: { label: 'Saiu para entrega', tone: 'progress' },
  Delivered: { label: 'Entregue', tone: 'success' },
  Completed: { label: 'Concluído', tone: 'success' },
  Canceled: { label: 'Cancelado', tone: 'danger' },
};

export const PAYMENT_STATUS: Record<string, { label: string; tone: StatusTone }> = {
  Unpaid: { label: 'A receber', tone: 'warning' },
  PartiallyPaid: { label: 'Pago em parte', tone: 'warning' },
  Paid: { label: 'Pago', tone: 'success' },
};

/** Canais que o atendente escolhe ao lançar um pedido manual (os demais nascem na loja, cardápio e PDV). */
export const MANUAL_CHANNELS: Record<string, string> = {
  Pos: 'Balcão',
  Phone: 'Telefone',
  Whatsapp: 'WhatsApp',
};

export const CHANNEL_LABELS: Record<string, string> = {
  ...MANUAL_CHANNELS,
  Ecommerce: 'Loja virtual',
  Menu: 'Cardápio digital',
  Table: 'Mesa',
  Delivery: 'Delivery',
  ServiceOrder: 'Ordem de serviço',
  Appointment: 'Agendamento',
  Marketplace: 'Marketplace',
};

export const SERVICE_TYPES: Record<string, string> = {
  Counter: 'No balcão',
  Takeout: 'Retirada',
  Delivery: 'Entrega',
  DineIn: 'Consumo no local',
  Pickup: 'Retirar depois',
  Shipping: 'Envio (transportadora)',
};

export const PAYMENT_METHODS: Record<string, string> = {
  Cash: 'Dinheiro',
  Pix: 'Pix',
  CreditCard: 'Cartão de crédito',
  DebitCard: 'Cartão de débito',
  OnAccount: 'Fiado / conta do cliente',
  Voucher: 'Vale',
  StoreCredit: 'Crédito da loja',
  BankSlip: 'Boleto',
  Other: 'Outro',
};

const FLOW = ['Placed', 'Confirmed', 'InPreparation', 'Ready', 'Dispatched', 'Delivered', 'Completed'] as const;

/**
 * Próximos passos que fazem sentido para o tipo de atendimento (o backend aceita pular etapas).
 * Balcão/retirada não passam por "saiu para entrega"; consumo no local não "entrega".
 */
export function nextSteps(status: string, serviceType: string): { status: string; label: string }[] {
  if (status === 'Draft' || status === 'Completed' || status === 'Canceled') return [];
  const skip = new Set<string>(serviceType === 'Delivery' || serviceType === 'Shipping' ? [] : ['Dispatched', 'Delivered']);
  const after = FLOW.slice(FLOW.indexOf(status as (typeof FLOW)[number]) + 1).filter((s) => !skip.has(s));
  const labels: Record<string, string> = {
    Confirmed: 'Confirmar', InPreparation: 'Iniciar preparo', Ready: 'Marcar como pronto', Dispatched: 'Saiu para entrega', Delivered: 'Entregue', Completed: 'Concluir',
  };
  // O próximo passo natural + atalho para concluir.
  const steps = after.slice(0, 1).map((s) => ({ status: s, label: labels[s]! }));
  if (after.length > 1) steps.push({ status: 'Completed', label: labels.Completed! });
  return steps;
}

/** Troco do dinheiro (só quando recebeu mais do que paga). */
export const changeFor = (amount: number, received: number | null): number => (received && received > amount ? Math.round((received - amount) * 100) / 100 : 0);

/** Situação do orçamento; "vencido" é calculado pela validade. */
export function quoteStatus(status: string, expired: boolean): { label: string; tone: StatusTone } {
  if (status === 'Converted') return { label: 'Virou pedido', tone: 'success' };
  if (status === 'Rejected') return { label: 'Recusado', tone: 'neutral' };
  return expired ? { label: 'Vencido', tone: 'danger' } : { label: 'Aberto', tone: 'info' };
}

/** Texto do orçamento para mandar pelo WhatsApp. */
export function quoteWhatsappText(q: { number: number; customerName?: string | null; total: number; validUntil: string; lines: { quantity: number; name: string; total: number }[] }, company: string, money: (v: number) => string, date: (v: string) => string): string {
  const items = q.lines.map((l) => `• ${l.quantity.toLocaleString('pt-BR')}× ${l.name} — ${money(l.total)}`).join('\n');
  return `Olá${q.customerName ? `, ${q.customerName.split(' ')[0]}` : ''}! Segue o orçamento nº ${q.number} da ${company}:\n\n${items}\n\n*Total: ${money(q.total)}*\nVálido até ${date(q.validUntil)}.\n\nPosso confirmar o pedido?`;
}

/** "2026-12-03" → "03/12/2026" sem converter fuso (data pura, como a validade do orçamento). */
export const dateOnly = (value: string): string => value.slice(0, 10).split('-').reverse().join('/');

/** "10% (até R$ 30) · mínimo R$ 100 · 1ª compra" */
export function couponRule(c: { kind: string; value: number; maxDiscount?: number | null; minimumOrder?: number | null; firstPurchaseOnly: boolean }, money: (v: number) => string): string {
  const main = c.kind === 'Percent' ? `${c.value}%${c.maxDiscount ? ` (até ${money(c.maxDiscount)})` : ''}` : c.kind === 'Amount' ? `${money(c.value)} de desconto` : 'Frete grátis';
  return [main, c.minimumOrder ? `mínimo ${money(c.minimumOrder)}` : null, c.firstPurchaseOnly ? '1ª compra' : null].filter(Boolean).join(' · ');
}
