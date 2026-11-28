import type { FoodOrderDto } from '@orbe/api-client';
import { describe, expect, it } from 'vitest';
import { columnOf, groupByColumn, mapsUrl, menuUrl, minutesSince, newArrivals, ringing, ticketHtml, toCollect } from './board';

const base: FoodOrderDto = {
  id: 'o1',
  orderId: 's1',
  number: 12,
  type: 'Delivery',
  status: 'New',
  paymentMethod: 'CashOnDelivery',
  changeFor: 100,
  paid: false,
  customerName: 'Maria <script>',
  customerPhone: '11977776666',
  address: { postalCode: '01310200', street: 'Rua A', number: '10', complement: null, district: 'Centro', city: 'São Paulo', state: 'SP', reference: 'Portão azul' },
  areaName: 'Até 3 km',
  lines: [{ name: 'Pizza', quantity: 1, options: 'Grande · Sabores: Calabresa, Camarão', notes: 'sem cebola', total: 78 }],
  itemsTotal: 78,
  deliveryFee: 8,
  discount: 0,
  total: 86,
  notes: null,
  scheduledFor: null,
  etaMinMinutes: 40,
  etaMaxMinutes: 60,
  placedAt: '2026-11-28T20:00:00Z',
  receivedAt: '2026-11-28T20:00:00Z',
  acceptedAt: null,
  readyAt: null,
  dispatchedAt: null,
  completedAt: null,
  courierId: null,
  courierName: null,
  cancelReason: null,
  late: false,
  trackingToken: 'x',
  history: [],
  chargeId: null,
};

describe('painel de pedidos (F5-FE-04)', () => {
  it('coloca cada status na coluna certa', () => {
    expect(columnOf(base)).toBe('New');
    expect(columnOf({ status: 'Rejected' })).toBe('Done');
    expect(columnOf({ status: 'AwaitingPayment' })).toBeNull();
    const grouped = groupByColumn([base, { ...base, id: 'o2', status: 'Preparing' }, { ...base, id: 'o3', status: 'Completed', completedAt: '2026-11-28T21:00:00Z' }]);
    expect(grouped.New).toHaveLength(1);
    expect(grouped.Preparing).toHaveLength(1);
    expect(grouped.Done).toHaveLength(1);
  });

  it('RN-FOOD-04: toca enquanto houver pedido novo e destaca só os que chegaram', () => {
    expect(ringing([base])).toBe(true);
    expect(ringing([{ ...base, status: 'Preparing' }])).toBe(false);
    expect(newArrivals(new Set(['o1']), [base, { ...base, id: 'o9' }])).toEqual(['o9']);
  });

  it('conta minutos desde a chegada e o valor a cobrar na entrega', () => {
    expect(minutesSince(base, new Date('2026-11-28T20:07:30Z'))).toBe(7);
    expect(toCollect(base)).toBe(86);
    expect(toCollect({ ...base, paymentMethod: 'OnlinePix' })).toBe(0);
  });

  it('comanda escapa o HTML e destaca a observação', () => {
    const html = ticketHtml(base, 'Bella Napoli', { title: 'Pedido #12', delivery: 'Entrega', pickup: 'Retirada', payment: 'Dinheiro', changeFor: 'Troco para R$ 100', total: 'Total', deliveryFee: 'Entrega', toCollect: 'Cobrar R$ 86', paid: 'Pago' });
    expect(html).toContain('Maria &lt;script&gt;');
    expect(html).toContain('*** sem cebola ***');
    expect(html).toContain('Cobrar R$ 86');
  });

  it('monta os links do cardápio e do mapa', () => {
    expect(menuUrl('bellanapoli.localhost')).toBe('http://bellanapoli.localhost:3001/cardapio');
    expect(menuUrl('pizzaria.com.br')).toBe('https://pizzaria.com.br/cardapio');
    expect(mapsUrl(base.address!)).toContain('destination=Rua%20A');
  });
});
