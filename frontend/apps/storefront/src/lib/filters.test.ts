import { describe, expect, it } from 'vitest';
import { activeCount, parseFilters, toApiParams, toSearch, toggleAttr } from './filters';

describe('filtros da vitrine (F4-FE-02)', () => {
  it('lê a URL ignorando valores inválidos', () => {
    const f = parseFilters({ minPrice: '10,5', maxPrice: 'abc', inStock: '1', attr: ['Cor:Azul', 'lixo', 'Cor:Azul'], sort: 'hack' });
    expect(f).toEqual({ minPrice: 10.5, maxPrice: undefined, inStock: true, attr: ['Cor:Azul'], sort: 'relevance' });
  });

  it('monta a query mantendo a busca e sem página', () => {
    const f = parseFilters({ attr: 'Tamanho:M', sort: 'price_asc' });
    expect(toSearch({ q: 'camiseta' }, f)).toBe('q=camiseta&attr=Tamanho%3AM&sort=price_asc');
    expect(toApiParams(f)).toEqual({ attr: ['Tamanho:M'], sort: 'price_asc' });
    expect(toApiParams(parseFilters({}))).toEqual({});
  });

  it('liga e desliga uma opção e conta os filtros ativos', () => {
    let f = parseFilters({ inStock: '1' });
    f = toggleAttr(f, 'Cor', 'Preto');
    expect(f.attr).toEqual(['Cor:Preto']);
    expect(activeCount(f)).toBe(2);
    expect(toggleAttr(f, 'Cor', 'Preto').attr).toEqual([]);
  });
});
