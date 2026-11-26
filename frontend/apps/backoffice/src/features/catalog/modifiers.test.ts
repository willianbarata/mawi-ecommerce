import { describe, expect, it } from 'vitest';
import { describeChoice, priceRange, validateGroup } from './modifiers';

describe('complementos', () => {
  it('descreve a regra de escolha', () => {
    expect(describeChoice({ min: 1, max: 1 })).toBe('Obrigatório · escolha 1');
    expect(describeChoice({ min: 0, max: 3 })).toBe('Opcional · escolha até 3');
    expect(describeChoice({ min: 1, max: 2 })).toBe('Obrigatório · escolha de 1 a 2');
  });

  it('mostra a faixa de preço das opções', () => {
    expect(priceRange([{ price: 0 }])).toBe('Sem acréscimo');
    expect(priceRange([{ price: 2 }, { price: 5 }])).toMatch(/2,00.*5,00/);
  });

  it('valida como o domínio: mínimo ≤ máximo e ao menos uma opção', () => {
    expect(validateGroup({ name: 'Borda', min: 2, max: 1, options: [{ name: 'Catupiry', price: 8 }] })).toMatch(/mínimo/);
    expect(validateGroup({ name: 'Borda', min: 0, max: 1, options: [{ name: '', price: 0 }] })).toMatch(/opção/);
    expect(validateGroup({ name: 'Borda', min: 0, max: 1, options: [{ name: 'Catupiry', price: 8 }] })).toBeNull();
  });
});
