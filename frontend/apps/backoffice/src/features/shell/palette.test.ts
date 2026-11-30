import { describe, expect, it } from 'vitest';
import { isPaletteShortcut, readEstablishment, setActiveTenant, writeEstablishment, matchEntries, moveIndex, normalize, shouldSearch, type PaletteEntry } from './palette';

const entries: PaletteEntry[] = [
  { key: 'a', kind: 'screen', label: 'Orçamentos', href: '/vendas/orcamentos' },
  { key: 'b', kind: 'action', label: 'Nova venda', href: '/vendas/novo' },
  { key: 'c', kind: 'screen', label: 'Clientes', href: '/clientes' },
];

describe('paleta Ctrl+K (F1-FE-10)', () => {
  it('ignora acentos e caixa', () => {
    expect(normalize(' Orçamento ')).toBe('orcamento');
    expect(matchEntries(entries, 'orcam').map((e) => e.key)).toEqual(['a']);
  });

  it('exige todas as palavras e mostra tudo sem busca', () => {
    expect(matchEntries(entries, 'nova venda').map((e) => e.key)).toEqual(['b']);
    expect(matchEntries(entries, 'nova cliente')).toEqual([]);
    expect(matchEntries(entries, '')).toHaveLength(3);
  });

  it('setas dão a volta na lista', () => {
    expect(moveIndex(0, -1, 3)).toBe(2);
    expect(moveIndex(2, 1, 3)).toBe(0);
    expect(moveIndex(0, 1, 0)).toBe(0);
  });

  it('busca no servidor a partir de 2 letras e abre com Ctrl/Cmd+K', () => {
    expect(shouldSearch(' a ')).toBe(false);
    expect(shouldSearch('ab')).toBe(true);
    expect(isPaletteShortcut({ key: 'k', ctrlKey: true, metaKey: false })).toBe(true);
    expect(isPaletteShortcut({ key: 'K', ctrlKey: false, metaKey: true })).toBe(true);
    expect(isPaletteShortcut({ key: 'k', ctrlKey: false, metaKey: false })).toBe(false);
  });

  it('unidade guardada vale só para a empresa em que foi escolhida', () => {
    const store = new Map<string, string>();
    Object.defineProperty(globalThis, 'window', { configurable: true, value: { localStorage: { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => store.set(k, v), removeItem: (k: string) => store.delete(k) } } });
    setActiveTenant('t1');
    writeEstablishment('u1');
    expect(readEstablishment()).toBe('u1');
    setActiveTenant('t2');
    expect(readEstablishment()).toBeUndefined();
    setActiveTenant(undefined);
    expect(readEstablishment()).toBeUndefined();
  });
});
