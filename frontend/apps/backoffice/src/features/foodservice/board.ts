import type { FoodOrderDto } from '@orbe/api-client';
import { formatDateTime, formatMoney } from '@orbe/utils';

export type Column = 'New' | 'Preparing' | 'Ready' | 'OutForDelivery' | 'Done';

export const COLUMNS: Column[] = ['New', 'Preparing', 'Ready', 'OutForDelivery', 'Done'];

/** Coluna do kanban (F5-FE-04): concluídos, recusados e cancelados ficam juntos em "Concluídos". */
export function columnOf(order: Pick<FoodOrderDto, 'status'>): Column | null {
  switch (order.status) {
    case 'New':
    case 'Preparing':
    case 'Ready':
    case 'OutForDelivery':
      return order.status;
    case 'Completed':
    case 'Rejected':
    case 'Canceled':
      return 'Done';
    default:
      return null;
  }
}

export function groupByColumn(orders: FoodOrderDto[]): Record<Column, FoodOrderDto[]> {
  const result: Record<Column, FoodOrderDto[]> = { New: [], Preparing: [], Ready: [], OutForDelivery: [], Done: [] };
  for (const o of orders) {
    const column = columnOf(o);
    if (column) result[column].push(o);
  }
  result.Done.sort((a, b) => (b.completedAt ?? b.placedAt).localeCompare(a.completedAt ?? a.placedAt));
  return result;
}

/** Minutos desde que o pedido entrou no painel (ou desde o aceite, nas colunas seguintes). */
export function minutesSince(order: Pick<FoodOrderDto, 'receivedAt' | 'placedAt' | 'acceptedAt' | 'status'>, now: Date): number {
  const start = order.status === 'New' ? (order.receivedAt ?? order.placedAt) : (order.acceptedAt ?? order.receivedAt ?? order.placedAt);
  return Math.max(0, Math.floor((now.getTime() - new Date(start).getTime()) / 60000));
}

/** Pedidos que ainda tocam o alarme (RN-FOOD-04): todo pedido em "Novos". */
export function ringing(orders: FoodOrderDto[]): boolean {
  return orders.some((o) => o.status === 'New');
}

/** Ids que acabaram de chegar em "Novos" (para destacar e tocar o som). */
export function newArrivals(previous: Set<string>, orders: FoodOrderDto[]): string[] {
  return orders.filter((o) => o.status === 'New' && !previous.has(o.id)).map((o) => o.id);
}

/** Valor a cobrar na entrega (dinheiro, cartão ou Pix na entrega). */
export function toCollect(order: Pick<FoodOrderDto, 'paid' | 'paymentMethod' | 'total'>): number {
  return order.paid || order.paymentMethod === 'OnlinePix' ? 0 : order.total;
}

const esc = (v: string) => v.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!);

export interface TicketLabels {
  title: string;
  delivery: string;
  pickup: string;
  payment: string;
  changeFor: string;
  total: string;
  deliveryFee: string;
  toCollect: string;
  paid: string;
}

/**
 * Comanda em HTML para impressão pelo navegador (solução provisória até o agente de impressão — F7):
 * fonte grande, 80 mm, itens com complementos e observações destacadas, endereço e troco.
 */
export function ticketHtml(order: FoodOrderDto, storeName: string, labels: TicketLabels): string {
  const lines = order.lines
    .map(
      (l) =>
        `<div class="line"><b>${l.quantity}x ${esc(l.name)}</b>${l.options ? `<div>${esc(l.options)}</div>` : ''}${l.notes ? `<div class="obs">*** ${esc(l.notes)} ***</div>` : ''}</div>`,
    )
    .join('');
  const address = order.address
    ? `<div class="block">${esc(order.address.street)}, ${esc(order.address.number)}${order.address.complement ? ` — ${esc(order.address.complement)}` : ''}<br/>${esc(order.address.district)} · ${esc(order.address.city)}${order.address.reference ? `<br/>${esc(order.address.reference)}` : ''}</div>`
    : '';
  const collect = toCollect(order);
  return `<!doctype html><html><head><meta charset="utf-8"><title>${esc(labels.title)}</title><style>
@page { size: 80mm auto; margin: 4mm; }
body { font-family: monospace; font-size: 15px; width: 72mm; margin: 0; }
h1 { font-size: 22px; margin: 0 0 4px; }
.line { border-bottom: 1px dashed #000; padding: 4px 0; }
.obs { font-weight: bold; text-transform: uppercase; }
.block { margin: 6px 0; }
</style></head><body>
<div>${esc(storeName)}</div>
<h1>${esc(labels.title)}</h1>
<div>${esc(order.type === 'Delivery' ? labels.delivery : labels.pickup)} · ${esc(formatDateTime(order.receivedAt ?? order.placedAt))}</div>
<div class="block"><b>${esc(order.customerName)}</b> · ${esc(order.customerPhone)}</div>
${address}
${lines}
${order.notes ? `<div class="obs">${esc(order.notes)}</div>` : ''}
<div class="block">${order.deliveryFee > 0 ? `${esc(labels.deliveryFee)}: ${esc(formatMoney(order.deliveryFee))}<br/>` : ''}<b>${esc(labels.total)}: ${esc(formatMoney(order.total))}</b></div>
<div class="block">${esc(labels.payment)}${order.changeFor ? ` · ${esc(labels.changeFor)}` : ''}<br/><b>${collect > 0 ? esc(labels.toCollect) : esc(labels.paid)}</b></div>
<script>window.onload = () => { window.print(); setTimeout(() => window.close(), 300); };</script>
</body></html>`;
}

/** Endereço do cardápio público para o QR Code e o material impresso. */
export function menuUrl(domain: string): string {
  const host = domain.trim().toLowerCase();
  return host.endsWith('.localhost') ? `http://${host}:3001/cardapio` : `https://${host}/cardapio`;
}

/** Link de rota no Google Maps para o app do entregador. */
export function mapsUrl(address: NonNullable<FoodOrderDto['address']>): string {
  const q = `${address.street}, ${address.number} - ${address.district}, ${address.city} - ${address.state}, ${address.postalCode}`;
  return `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(q)}`;
}
