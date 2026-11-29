import { describe, expect, it } from 'vitest';
import { arrivals, loadPending, minutesSince, nextTicketStatus, savePending, tableUrl, ticketTone, type PendingTabItem } from './dining';

const now = new Date('2026-11-29T15:00:00Z');
const ago = (m: number) => new Date(now.getTime() - m * 60000).toISOString();

describe('salão e cozinha', () => {
  it('KDS colore pelo tempo: verde até 10 min, amarelo até 20, vermelho depois', () => {
    expect(ticketTone(ago(4), now, 10, 20)).toBe('ok');
    expect(ticketTone(ago(12), now, 10, 20)).toBe('warn');
    expect(ticketTone(ago(25), now, 10, 20)).toBe('late');
    expect(minutesSince(ago(7), now)).toBe(7);
  });

  it('ticket avança novo → preparando → pronto → entregue', () => {
    expect(nextTicketStatus('New')).toBe('Preparing');
    expect(nextTicketStatus('Preparing')).toBe('Ready');
    expect(nextTicketStatus('Ready')).toBe('Done');
    expect(nextTicketStatus('Done')).toBeNull();
    expect(arrivals(new Set(['a']), ['a', 'b'])).toEqual(['b']);
  });

  it('QR da mesa aponta para a página da mesa na loja', () => {
    expect(tableUrl('bellanapoli.localhost', 'abc')).toBe('http://bellanapoli.localhost:3001/mesa/abc');
    expect(tableUrl('pizzaria.com.br', 'abc')).toBe('https://pizzaria.com.br/mesa/abc');
  });

  it('CA-FOOD-05: itens lançados sem internet ficam no aparelho com o mesmo clientId', () => {
    const store = new Map<string, string>();
    const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => void store.set(k, v), removeItem: (k: string) => void store.delete(k) };
    const item: PendingTabItem = { clientId: 'c1', itemId: 'i', variantId: null, quantity: 1, notes: null, modifiers: [], name: 'Prato', description: null, unitEstimate: 60 };
    savePending(storage, 'tab', [item]);
    expect(loadPending(storage, 'tab')).toEqual([item]);
    savePending(storage, 'tab', []);
    expect(loadPending(storage, 'tab')).toEqual([]);
  });
});
