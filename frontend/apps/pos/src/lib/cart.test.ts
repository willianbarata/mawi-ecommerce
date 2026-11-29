import { describe, expect, it } from 'vitest';
import { addLine, addPayment, cashShortcuts, changeAmount, countedTotal, localTotals, looksLikeCode, parseScan, remainingAmount, setQuantity, type CartLine } from './cart';

const item = (itemId: string, price: number, quantity = 1, fractional = false): Omit<CartLine, 'key'> => ({ itemId, variantId: null, name: itemId, unit: 'UN', price, quantity, fractional });

describe('tela de venda', () => {
  it('multiplicador 3* e quantidade decimal', () => {
    expect(parseScan('3*7891000100103')).toEqual({ quantity: 3, code: '7891000100103' });
    expect(parseScan('0,5*00123')).toEqual({ quantity: 0.5, code: '00123' });
    expect(parseScan(' 7891000200209 ')).toEqual({ quantity: 1, code: '7891000200209' });
    expect(looksLikeCode('7891000200209')).toBe(true);
    expect(looksLikeCode('café')).toBe(false);
  });

  it('bipar o mesmo item soma a quantidade; item pesado fica em linha própria', () => {
    let lines = addLine([], item('a', 10));
    lines = addLine(lines, item('a', 10, 2));
    expect(lines).toHaveLength(1);
    expect(lines[0]!.quantity).toBe(3);
    lines = addLine(lines, item('kg', 31.8, 0.5, true));
    lines = addLine(lines, item('kg', 31.8, 0.25, true));
    expect(lines).toHaveLength(3);
    expect(setQuantity(lines, lines[0]!.key, 0)).toHaveLength(2);
  });

  it('CA-POS-01: R$ 43,70 pagos com R$ 50 em dinheiro dão troco de R$ 6,30', () => {
    const lines = [item('a', 10), item('b', 15.5), item('c', 18.2)].reduce<CartLine[]>((acc, l) => addLine(acc, l), []);
    const { total } = localTotals(lines);
    expect(total).toBe(43.7);
    const payments = addPayment(total, [], 'Cash', 50);
    expect(remainingAmount(total, payments)).toBe(0);
    expect(changeAmount(payments)).toBe(6.3);
    expect(payments[0]).toEqual({ method: 'Cash', amount: 43.7, received: 50 });
    expect(cashShortcuts(43.7)).toEqual([43.7, 50, 100, 200]);
  });

  it('CA-POS-02: R$ 60 no Pix + R$ 40 no cartão fecham R$ 100; cartão não passa do que falta', () => {
    let payments = addPayment(100, [], 'Pix', 60);
    payments = addPayment(100, payments, 'CreditCard', 70, 'VISA NSU 1');
    expect(payments.map((p) => p.amount)).toEqual([60, 40]);
    expect(remainingAmount(100, payments)).toBe(0);
    expect(changeAmount(payments)).toBe(0);
  });

  it('desconto local igual ao do servidor e contagem do fechamento (CA-POS-04)', () => {
    expect(localTotals([{ ...item('a', 10, 10), key: 'a' }], { percent: 25 })).toEqual({ subtotal: 100, discount: 25, total: 75 });
    expect(countedTotal({ '200': 2, '100': 1, '10': 1, '2': 1 })).toBe(512);
  });
});
