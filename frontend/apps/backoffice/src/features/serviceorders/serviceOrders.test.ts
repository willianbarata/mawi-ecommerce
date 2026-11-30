import { describe, expect, it } from 'vitest';
import { dueState, proposedTotal, publicLink } from './serviceOrders';

describe('OS: prazo e orçamento', () => {
  const now = new Date('2026-12-07T14:00:00');

  it('prazo vencido, de hoje, futuro e OS encerrada', () => {
    expect(dueState(new Date('2026-12-07T10:00:00').toISOString(), 'InProgress', now)).toBe('overdue');
    expect(dueState(new Date('2026-12-07T18:00:00').toISOString(), 'Open', now)).toBe('today');
    expect(dueState(new Date('2026-12-09T18:00:00').toISOString(), 'Approved', now)).toBe('later');
    expect(dueState(new Date('2026-12-01T18:00:00').toISOString(), 'Delivered', now)).toBe('none');
    expect(dueState(null, 'Open', now)).toBe('none');
  });

  it('opções do mesmo grupo contam uma vez (a maior) no total proposto', () => {
    expect(
      proposedTotal([
        { total: 80, optionGroup: null, status: 'Proposed' },
        { total: 800, optionGroup: 'tela', status: 'Proposed' },
        { total: 450, optionGroup: 'tela', status: 'Proposed' },
      ]),
    ).toBe(880);
  });

  it('link público usa a porta da loja local em desenvolvimento', () => {
    expect(publicLink('oficina.localhost', '/orcamento/abc')).toBe('http://oficina.localhost:3001/orcamento/abc');
    expect(publicLink('oficina.com.br', '/os/x')).toBe('https://oficina.com.br/os/x');
    expect(publicLink(null, '/os/x')).toBeNull();
  });
});

describe('OS: chave dos itens do checklist', () => {
  it('gera chave sem acento e sem repetir', async () => {
    const { fieldKey } = await import('./serviceOrders');
    const used = new Set<string>();
    const a = fieldKey('Km atual', used);
    used.add(a);
    expect(a).toBe('km_atual');
    expect(fieldKey('Km atual', used)).toBe('km_atual_2');
    expect(fieldKey('Avarias na lataria?', new Set())).toBe('avarias_na_lataria');
    expect(fieldKey('???', new Set())).toBe('item');
  });
});
