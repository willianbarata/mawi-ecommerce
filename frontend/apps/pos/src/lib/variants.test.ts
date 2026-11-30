import { describe, expect, it } from 'vitest';
import { sortVariants } from './variants';

describe('grade do PDV', () => {
  it('ordena por tamanho natural e depois pela cor', () => {
    const labels = ['GG / Azul', 'P / Preto', 'GG / Branco', 'M / Preto', 'M / Azul', 'P / Azul', 'G / Branco'].map((label) => ({ label }));
    expect(sortVariants(labels).map((v) => v.label)).toEqual(['P / Azul', 'P / Preto', 'M / Azul', 'M / Preto', 'G / Branco', 'GG / Azul', 'GG / Branco']);
  });

  it('numeração pelo valor', () => {
    expect(sortVariants(['42', '38', '40'].map((label) => ({ label }))).map((v) => v.label)).toEqual(['38', '40', '42']);
  });
});
