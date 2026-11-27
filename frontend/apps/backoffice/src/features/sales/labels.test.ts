import { describe, expect, it } from 'vitest';
import { changeFor, nextSteps } from './labels';

describe('vendas', () => {
  it('sugere o próximo passo e o atalho para concluir conforme o atendimento', () => {
    expect(nextSteps('Placed', 'Delivery').map((s) => s.status)).toEqual(['Confirmed', 'Completed']);
    expect(nextSteps('Ready', 'Delivery').map((s) => s.status)).toEqual(['Dispatched', 'Completed']);
    expect(nextSteps('Ready', 'Counter').map((s) => s.status)).toEqual(['Completed']);
    expect(nextSteps('Completed', 'Counter')).toEqual([]);
    expect(nextSteps('Draft', 'Counter')).toEqual([]);
  });

  it('calcula o troco só quando recebe mais', () => {
    expect(changeFor(18, 20)).toBe(2);
    expect(changeFor(18, 18)).toBe(0);
    expect(changeFor(18, null)).toBe(0);
  });
});

describe('orçamentos', () => {
  it('mostra a validade sem mudar o dia por causa do fuso', async () => {
    const { dateOnly, quoteStatus } = await import('./labels');
    expect(dateOnly('2026-12-03')).toBe('03/12/2026');
    expect(quoteStatus('Open', true).label).toBe('Vencido');
    expect(quoteStatus('Converted', false).label).toBe('Virou pedido');
  });
});

describe('cupons', () => {
  it('descreve a regra do cupom', async () => {
    const { couponRule } = await import('./labels');
    const money = (v: number) => `R$ ${v}`;
    expect(couponRule({ kind: 'Percent', value: 10, maxDiscount: 30, minimumOrder: 100, firstPurchaseOnly: true }, money)).toBe('10% (até R$ 30) · mínimo R$ 100 · 1ª compra');
    expect(couponRule({ kind: 'FreeShipping', value: 0, firstPurchaseOnly: false }, money)).toBe('Frete grátis');
  });
});
