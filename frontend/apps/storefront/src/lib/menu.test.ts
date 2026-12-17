import type { PublicMenuGroupDto, PublicMenuItemDto } from '@mawi/api-client';
import { describe, expect, it } from 'vitest';
import { addLine, badgeKeys, bagEstimate, describe as describeLine, estimateUnit, forVariant, lineKey, setQuantity, startingPrice, toRequestLines, type BagLine } from './menu';

const flavors: PublicMenuGroupDto = {
  id: 'g1',
  name: 'Sabores',
  min: 1,
  max: 4,
  allowRepeat: false,
  pricing: 'Highest',
  kind: 'PizzaFlavors',
  variantLimits: [
    { variantId: 'broto', max: 1 },
    { variantId: 'grande', max: 2 },
  ],
  options: [
    { id: 'cal', name: 'Calabresa', price: 35, available: true, variantPrices: [{ variantId: 'grande', price: 50 }] },
    { id: 'cam', name: 'Camarão', price: 45, available: true, variantPrices: [{ variantId: 'grande', price: 70 }] },
  ],
};

const borda: PublicMenuGroupDto = { id: 'g2', name: 'Borda', min: 0, max: 1, allowRepeat: false, pricing: 'Sum', kind: 'Standard', variantLimits: null, options: [{ id: 'cat', name: 'Catupiry', price: 8, available: true, variantPrices: null }] };

const pizza: PublicMenuItemDto = {
  id: 'pizza',
  slug: 'pizza',
  name: 'Pizza',
  description: null,
  price: 0,
  compareAtPrice: null,
  promotionName: null,
  thumb: null,
  medium: null,
  available: true,
  tags: ['Mais pedido', 'picante'],
  variants: [
    { id: 'broto', label: 'Broto', price: 0, available: true },
    { id: 'grande', label: 'Grande', price: 0, available: true },
  ],
  modifierGroups: [flavors, borda],
};

describe('cardápio (F5-FE-02)', () => {
  it('ajusta preço e limite de sabores ao tamanho', () => {
    const grande = forVariant(flavors, 'grande');
    expect(grande.max).toBe(2);
    expect(grande.options.map((o) => o.price)).toEqual([50, 70]);
    expect(forVariant(flavors, 'broto').max).toBe(1);
    expect(forVariant(flavors, null)).toBe(flavors);
  });

  it('CA-FOOD-01: meio calabresa meio camarão grande pelo maior + borda', () => {
    const selection = { g1: { cal: 1, cam: 1 }, g2: { cat: 1 } };
    expect(estimateUnit(pizza, 'grande', selection)).toBe(78);
    expect(describeLine(pizza, 'grande', selection)).toBe('Grande · Sabores: Calabresa, Camarão · Borda: Catupiry');
  });

  it('mostra "a partir de" com o tamanho e sabor mais baratos', () => {
    expect(startingPrice(pizza)).toEqual({ price: 35, fromLabel: true });
  });

  it('soma linhas iguais e separa escolhas diferentes', () => {
    const base = { itemId: 'pizza', variantId: 'grande', notes: null, name: 'Pizza', options: null, unitEstimate: 78 };
    const a: BagLine = { ...base, key: lineKey('pizza', 'grande', { g1: { cal: 1 } }, null), quantity: 1, selection: { g1: { cal: 1 } } };
    const b: BagLine = { ...base, key: lineKey('pizza', 'grande', { g1: { cam: 1 } }, null), quantity: 1, selection: { g1: { cam: 1 } } };
    let bag = addLine(addLine([], a), a);
    expect(bag).toHaveLength(1);
    expect(bag[0]!.quantity).toBe(2);
    bag = addLine(bag, b);
    expect(bag).toHaveLength(2);
    expect(bagEstimate(bag)).toBe(234);
    bag = setQuantity(bag, b.key, 0);
    expect(bag).toHaveLength(1);
    expect(toRequestLines(bag)[0]).toEqual({ itemId: 'pizza', variantId: 'grande', quantity: 2, notes: null, modifiers: [{ groupId: 'g1', optionId: 'cal', quantity: 1 }] });
  });

  it('converte tags do catálogo em selos', () => {
    expect(badgeKeys(pizza.tags)).toEqual(['menu.tagBestSeller', 'menu.tagSpicy']);
  });
});
